using System.Net;
using System.Text.RegularExpressions;

namespace Recruitment.Gorilla.API.Services;

/// <summary>
/// The fixed set of candidate emails (#15), the merge tags each may use, and how a text becomes an email. Pure: no
/// database, so all of it is unit tested directly.
/// </summary>
public static partial class CandidateEmailTemplates
{
    public const string ApplicationReceived = "ApplicationReceived";
    public const string TechnicalAssessment = "TechnicalAssessment";
    public const string InterviewInvitation = "InterviewInvitation";
    public const string InterviewCancelled = "InterviewCancelled";
    public const string StatusUpdate = "StatusUpdate";
    public const string Rejection = "Rejection";

    public const int MaxSubjectLength = 200;
    public const int MaxBodyLength = 10_000;

    /// <summary><c>Statuses</c> are the status changes it goes with. StatusUpdate covers every status no other names.</summary>
    public record Definition(string Key, string Name, string When, IReadOnlyList<string> Tags, params string[] Statuses);

    private static readonly string[] CommonTags = ["candidate_name", "role_title", "recruiter_name"];
    private static readonly string[] InterviewTags = [.. CommonTags, "interview_datetime", "interview_duration"];

    public static readonly IReadOnlyList<Definition> All =
    [
        new(ApplicationReceived, "Application received", "A candidate is added or their CV draft is approved.", CommonTags),
        new(TechnicalAssessment, "Technical assessment", "The status changes to Technical Assessment.", [.. CommonTags, "task_details"],
            "Technical Assessment"),
        new(InterviewInvitation, "Interview invitation", "An interview is scheduled, or moved after the candidate was invited. A calendar invite is attached.", InterviewTags,
            "Interview Scheduled"),
        new(InterviewCancelled, "Interview cancelled", "An interview the candidate was invited to is cancelled.", InterviewTags),
        new(StatusUpdate, "Status update", "Any other status change.", [.. CommonTags, "status"]),
        new(Rejection, "Rejection", "The status changes to Reject or Not Recommended.", CommonTags,
            "Reject", "Not Recommended"),
    ];

    public static Definition? Find(string? key) => All.FirstOrDefault(d => d.Key == key);

    /// <summary>The template that goes with a status change.</summary>
    public static string ForStatus(string status) =>
        All.FirstOrDefault(d => d.Statuses.Contains(status))?.Key ?? StatusUpdate;

    [GeneratedRegex(@"\{\{\s*([^{}]*?)\s*\}\}")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"https?://[^\s<>""]+[^\s<>"".,;:!?)\]']")]
    private static partial Regex UrlRegex();

    /// <summary>Why a template cannot be saved, or null when it is fine.</summary>
    public static string? Validate(Definition definition, string? subject, string? body)
    {
        if (ValidateText(subject, body) is string error) return error;

        var unknown = TagRegex().Matches(subject + "\n" + body)
            .Select(m => m.Groups[1].Value)
            .Where(t => !definition.Tags.Contains(t))
            .Distinct().ToList();
        return unknown.Count == 0
            ? null
            : $"This template cannot use {string.Join(", ", unknown.Select(t => $"{{{{{t}}}}}"))}. " +
              $"Available: {string.Join(", ", definition.Tags.Select(t => $"{{{{{t}}}}}"))}.";
    }

    /// <summary>The checks every candidate email passes, from a template or written by hand.</summary>
    public static string? ValidateText(string? subject, string? body)
    {
        if (string.IsNullOrWhiteSpace(subject)) return "A subject is required.";
        if (string.IsNullOrWhiteSpace(body)) return "A message is required.";
        if (subject.Trim().Length > MaxSubjectLength) return $"The subject cannot exceed {MaxSubjectLength} characters.";
        if (body.Length > MaxBodyLength) return $"The message cannot exceed {MaxBodyLength} characters.";
        return null;
    }

    /// <summary>Fills in the merge tags. A tag with no value becomes empty rather than reaching the candidate as braces.</summary>
    public static string Fill(string text, IReadOnlyDictionary<string, string> values) =>
        TagRegex().Replace(text, m => values.TryGetValue(m.Groups[1].Value, out var v) ? v : string.Empty);

    /// <summary>A subject is one line: a line break in a name or role must not reach the mail headers.</summary>
    public static string OneLine(string text)
    {
        var line = Regex.Replace(text, @"\s+", " ").Trim();
        return line.Length > MaxSubjectLength ? line[..MaxSubjectLength] : line;
    }

    /// <summary>
    /// Plain text to an HTML body: everything is encoded, blank lines separate paragraphs, and web addresses become
    /// links. There is no app branding or link, because the reader is outside the company and cannot sign in.
    /// </summary>
    public static string ToHtml(string text)
    {
        var paragraphs = text.Replace("\r\n", "\n").Trim()
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(p => $"<p style=\"margin:0 0 14px;\">{Encode(p.Trim('\n')).Replace("\n", "<br />")}</p>");
        return "<div style=\"font-family:-apple-system,Segoe UI,Roboto,Arial,sans-serif;font-size:15px;line-height:1.5;" +
               $"max-width:560px;color:#1a1a1a;\">{string.Join("\n", paragraphs)}</div>";
    }

    private static string Encode(string text)
    {
        var html = new System.Text.StringBuilder();
        var end = 0;
        foreach (Match m in UrlRegex().Matches(text))
        {
            html.Append(WebUtility.HtmlEncode(text[end..m.Index]));
            var url = WebUtility.HtmlEncode(m.Value);
            html.Append($"<a href=\"{url}\" style=\"color:#2b579a;\">{url}</a>");
            end = m.Index + m.Length;
        }
        return html.Append(WebUtility.HtmlEncode(text[end..])).ToString();
    }
}
