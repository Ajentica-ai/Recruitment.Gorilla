using System.Linq.Expressions;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Recruitment.Gorilla.API.Models;

namespace Recruitment.Gorilla.API.Services;

/// <summary>A parsed candidate search: a term, or a combination of smaller searches.</summary>
public abstract record SearchNode;
public sealed record SearchTerm(string Text, bool IsPhrase) : SearchNode;
public sealed record SearchNot(SearchNode Inner) : SearchNode;
public sealed record SearchAnd(SearchNode Left, SearchNode Right) : SearchNode;
public sealed record SearchOr(SearchNode Left, SearchNode Right) : SearchNode;

/// <summary>
/// The candidates list search (#14). Words are combined with AND unless the text says otherwise: <c>OR</c>,
/// <c>NOT</c> or a leading <c>-</c>, "exact phrases" and parentheses are understood. Operators are upper case, so
/// "research and development" is three ordinary words. Parsing never fails: a stray operator, quote or parenthesis
/// is ignored, because this is a search box and not a query language.
///
/// A term matches a candidate by name, email or phone (anywhere in the value), or by whole words and word beginnings
/// in Skills, Summary or the text of a CV. A term of one or two letters or digits would match nearly every name and
/// email that way ("C" is in every ".com"), so it matches only the beginning of a word in the name, and no email. The client's <c>utils/searchTerms.ts</c> highlights by the same rule.
/// </summary>
public static class CandidateSearch
{
    public const int MaxQueryLength = 500;
    public const int MaxTerms = 20;

    // InnoDB full-text defaults (innodb_ft_min_token_size, innodb_ft_max_token_size and the built-in stopword list).
    // A word outside them is not in the index, so MATCH would silently find nothing.
    private const int MinIndexedLength = 3;
    private const int MaxIndexedLength = 84;
    private static readonly HashSet<string> Stopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "about", "an", "are", "as", "at", "be", "by", "com", "de", "en", "for", "from", "how", "i", "in", "is",
        "it", "la", "of", "on", "or", "that", "the", "this", "to", "was", "what", "when", "where", "who", "will",
        "with", "und", "www",
    };

    /// <summary>Parses the search text, or returns null when it holds nothing to search for.</summary>
    public static SearchNode? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var tokens = Tokenize(text.Length > MaxQueryLength ? text[..MaxQueryLength] : text);
        var position = 0;
        SearchNode? result = null;
        while (position < tokens.Count)
        {
            result = And(result, ParseOr(tokens, ref position));
            // Only an unmatched ")" stops ParseOr early. Skip it and carry on.
            if (position < tokens.Count) position++;
        }
        return result;
    }

    /// <summary>The filter for a parsed search, for use in an EF query.</summary>
    public static Expression<Func<Candidate, bool>> ToPredicate(SearchNode node) => node switch
    {
        SearchTerm term => TermPredicate(term),
        SearchNot not => Not(ToPredicate(not.Inner)),
        SearchAnd and => Combine(ToPredicate(and.Left), ToPredicate(and.Right), Expression.AndAlso),
        SearchOr or => Combine(ToPredicate(or.Left), ToPredicate(or.Right), Expression.OrElse),
        _ => throw new ArgumentOutOfRangeException(nameof(node)),
    };

    /// <summary>
    /// The boolean-mode MATCH pattern for a term, or null when the full-text index cannot answer it: a word that is too
    /// short, a stopword, or one with symbols (C#, C++, node.js), which the index splits or drops.
    /// </summary>
    public static string? FullTextPattern(SearchTerm term)
    {
        var words = Words(term);
        if (!words.All(IsIndexed)) return null;
        return term.IsPhrase ? $"\"{string.Join(' ', words)}\"" : $"+{words[0]}*";
    }

    /// <summary>
    /// The regular expression used when <see cref="FullTextPattern"/> has none. It starts at a word boundary, so "Go"
    /// does not match "Django". A quoted term, a stopword, or a term of one or two letters or digits must also end at one, so "Go" does not match
    /// "Google" and "C" does not match "C++" or "C#".
    /// </summary>
    public static string WordRegex(SearchTerm term)
    {
        var body = string.Join(@"\s+", Words(term).Select(Escape));
        var wholeWord = term.IsPhrase || IsShort(term) || Stopwords.Contains(term.Text);
        return WordStart + body + (wholeWord ? @"(?![\p{L}\p{N}+#])" : "");
    }

    private const string WordStart = @"(?<![\p{L}\p{N}])";

    private static bool IsShort(SearchTerm term) => term.Text.Count(char.IsLetterOrDigit) < MinIndexedLength;

    private static string[] Words(SearchTerm term) =>
        term.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private static bool IsIndexed(string word) =>
        word.Length is >= MinIndexedLength and <= MaxIndexedLength &&
        word.All(char.IsLetterOrDigit) && !Stopwords.Contains(word);

    // Regex.Escape targets .NET. MySQL uses ICU, which rejects an escaped letter but accepts any escaped ASCII symbol.
    private static string Escape(string word)
    {
        var sb = new StringBuilder();
        foreach (var c in word)
        {
            if (c < 128 && !char.IsLetterOrDigit(c)) sb.Append('\\');
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static Expression<Func<Candidate, bool>> TermPredicate(SearchTerm term)
    {
        var text = term.Text;
        if (FullTextPattern(term) is string pattern)
            return c =>
                c.FullName.Contains(text) || c.Email.Contains(text) || (c.Phone != null && c.Phone.Contains(text)) ||
                EF.Functions.IsMatch(new[] { c.Skills, c.Summary }, pattern, MySqlMatchSearchMode.Boolean) ||
                c.CVFiles.Any(f => EF.Functions.IsMatch(f.RawText, pattern, MySqlMatchSearchMode.Boolean));

        var regex = WordRegex(term);
        if (IsShort(term))
        {
            var nameRegex = WordStart + Escape(text);
            return c =>
                Regex.IsMatch(c.FullName, nameRegex) || (c.Phone != null && c.Phone.Contains(text)) ||
                (c.Skills != null && Regex.IsMatch(c.Skills, regex)) ||
                (c.Summary != null && Regex.IsMatch(c.Summary, regex)) ||
                c.CVFiles.Any(f => f.RawText != null && Regex.IsMatch(f.RawText, regex));
        }

        return c =>
            c.FullName.Contains(text) || c.Email.Contains(text) || (c.Phone != null && c.Phone.Contains(text)) ||
            (c.Skills != null && Regex.IsMatch(c.Skills, regex)) ||
            (c.Summary != null && Regex.IsMatch(c.Summary, regex)) ||
            c.CVFiles.Any(f => f.RawText != null && Regex.IsMatch(f.RawText, regex));
    }

    private enum TokenKind { Term, Or, And, Not, Open, Close }
    private readonly record struct Token(TokenKind Kind, SearchTerm? Term = null);

    private static List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();
        var terms = 0;
        var i = 0;

        void AddTerm(string value, bool isPhrase)
        {
            value = value.Trim();
            // A term needs a letter or digit: a lone "&" or "/" would otherwise filter everything out.
            if (terms >= MaxTerms || !value.Any(char.IsLetterOrDigit)) return;
            tokens.Add(new Token(TokenKind.Term, new SearchTerm(value, isPhrase)));
            terms++;
        }

        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '(') { tokens.Add(new Token(TokenKind.Open)); i++; continue; }
            if (c == ')') { tokens.Add(new Token(TokenKind.Close)); i++; continue; }
            if (c == '-' && i + 1 < text.Length && !char.IsWhiteSpace(text[i + 1]))
            {
                tokens.Add(new Token(TokenKind.Not));
                i++;
                continue;
            }
            if (c == '"')
            {
                var end = text.IndexOf('"', i + 1);
                if (end < 0) end = text.Length;
                AddTerm(text[(i + 1)..end], isPhrase: true);
                i = end + 1;
                continue;
            }

            var start = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not ('"' or '(' or ')')) i++;
            var word = text[start..i];
            switch (word)
            {
                case "OR": tokens.Add(new Token(TokenKind.Or)); break;
                case "AND": tokens.Add(new Token(TokenKind.And)); break;
                case "NOT": tokens.Add(new Token(TokenKind.Not)); break;
                default: AddTerm(word.TrimEnd(',', ';'), isPhrase: false); break;
            }
        }
        return tokens;
    }

    private static SearchNode? ParseOr(List<Token> tokens, ref int position)
    {
        var left = ParseAnd(tokens, ref position);
        while (position < tokens.Count && tokens[position].Kind == TokenKind.Or)
        {
            position++;
            var right = ParseAnd(tokens, ref position);
            left = left is null ? right : right is null ? left : new SearchOr(left, right);
        }
        return left;
    }

    private static SearchNode? ParseAnd(List<Token> tokens, ref int position)
    {
        SearchNode? left = null;
        while (position < tokens.Count && tokens[position].Kind is not (TokenKind.Or or TokenKind.Close))
        {
            if (tokens[position].Kind == TokenKind.And) { position++; continue; }
            left = And(left, ParseFactor(tokens, ref position));
        }
        return left;
    }

    private static SearchNode? ParseFactor(List<Token> tokens, ref int position)
    {
        var negated = false;
        while (position < tokens.Count && tokens[position].Kind == TokenKind.Not) { negated = !negated; position++; }
        if (position >= tokens.Count) return null;

        SearchNode? node = null;
        if (tokens[position].Kind == TokenKind.Term)
        {
            node = tokens[position++].Term;
        }
        else if (tokens[position].Kind == TokenKind.Open)
        {
            position++;
            node = ParseOr(tokens, ref position);
            if (position < tokens.Count && tokens[position].Kind == TokenKind.Close) position++;
        }
        return node is not null && negated ? new SearchNot(node) : node;
    }

    private static SearchNode? And(SearchNode? left, SearchNode? right) =>
        left is null ? right : right is null ? left : new SearchAnd(left, right);

    private static Expression<Func<Candidate, bool>> Not(Expression<Func<Candidate, bool>> inner) =>
        Expression.Lambda<Func<Candidate, bool>>(Expression.Not(inner.Body), inner.Parameters);

    private static Expression<Func<Candidate, bool>> Combine(
        Expression<Func<Candidate, bool>> left, Expression<Func<Candidate, bool>> right,
        Func<Expression, Expression, BinaryExpression> join)
    {
        var parameter = left.Parameters[0];
        var rightBody = new ReplaceParameter(right.Parameters[0], parameter).Visit(right.Body);
        return Expression.Lambda<Func<Candidate, bool>>(join(left.Body, rightBody), parameter);
    }

    private sealed class ReplaceParameter(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
    }
}
