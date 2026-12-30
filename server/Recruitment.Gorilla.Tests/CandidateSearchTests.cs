using Recruitment.Gorilla.API.Services;

namespace Recruitment.Gorilla.Tests;

/// <summary>Parsing of the candidates search box (#14) and the pattern chosen for each term. No database.</summary>
public class CandidateSearchTests
{
    /// <summary>Writes a parsed search back out with every grouping explicit.</summary>
    private static string Show(SearchNode? node) => node switch
    {
        null => "",
        SearchTerm t => t.IsPhrase ? $"\"{t.Text}\"" : t.Text,
        SearchNot n => $"!{Show(n.Inner)}",
        SearchAnd a => $"({Show(a.Left)} & {Show(a.Right)})",
        SearchOr o => $"({Show(o.Left)} | {Show(o.Right)})",
        _ => throw new InvalidOperationException(),
    };

    [Theory]
    [InlineData("react", "react")]
    [InlineData("react node", "(react & node)")]
    [InlineData("react AND node", "(react & node)")]
    [InlineData("react OR vue", "(react | vue)")]
    [InlineData("react OR vue python", "(react | (vue & python))")] // AND binds tighter than OR
    [InlineData("(react OR vue) AND python", "((react | vue) & python)")]
    [InlineData("java NOT spring", "(java & !spring)")]
    [InlineData("java -spring", "(java & !spring)")]
    [InlineData("java -(spring OR hibernate)", "(java & !(spring | hibernate))")]
    [InlineData("\"machine learning\" python", "(\"machine learning\" & python)")]
    [InlineData("-\"team lead\"", "!\"team lead\"")]
    [InlineData("NOT NOT java", "java")]
    [InlineData("research and development", "((research & and) & development)")] // lower case is a word
    [InlineData("full-stack", "full-stack")]
    [InlineData("react, node;", "(react & node)")]
    public void Operators_phrases_and_groups_are_understood(string text, string expected) =>
        Assert.Equal(expected, Show(CandidateSearch.Parse(text)));

    [Theory]
    [InlineData("OR react", "react")]
    [InlineData("react OR", "react")]
    [InlineData("react NOT", "react")]
    [InlineData("react AND AND node", "(react & node)")]
    [InlineData("(react", "react")]
    [InlineData("react) node", "(react & node)")]
    [InlineData("\"machine learning", "\"machine learning\"")]
    [InlineData("react & node", "(react & node)")]
    public void Malformed_text_is_tolerated(string text, string expected) =>
        Assert.Equal(expected, Show(CandidateSearch.Parse(text)));

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("OR")]
    [InlineData("()")]
    [InlineData("\"\"")]
    [InlineData("- & /")]
    public void Text_with_nothing_to_search_for_is_no_filter(string? text) =>
        Assert.Null(CandidateSearch.Parse(text));

    [Fact]
    public void The_number_of_terms_and_the_nesting_are_bounded()
    {
        var many = Show(CandidateSearch.Parse(string.Join(' ', Enumerable.Repeat("ab", 100))));
        Assert.Equal(CandidateSearch.MaxTerms, many.Split("ab").Length - 1);

        Assert.Null(CandidateSearch.Parse(new string('(', 100_000)));
    }

    [Theory]
    [InlineData("react", false, "+react*")]
    [InlineData("react", true, "\"react\"")]
    [InlineData("machine learning", true, "\"machine learning\"")]
    [InlineData("C#", false, null)]
    [InlineData("C++", false, null)]
    [InlineData("Go", false, null)]
    [InlineData("node.js", false, null)]
    [InlineData("with", false, null)]          // stopword: never in the index
    [InlineData("head of sales", true, null)]  // a phrase holding a stopword
    public void The_full_text_index_is_used_only_for_words_it_holds(string text, bool phrase, string? expected) =>
        Assert.Equal(expected, CandidateSearch.FullTextPattern(new SearchTerm(text, phrase)));
}
