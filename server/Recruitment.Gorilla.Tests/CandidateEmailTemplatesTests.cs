using Recruitment.Gorilla.API.Services;

namespace Recruitment.Gorilla.Tests;

/// <summary>Merge tags, validation and HTML of candidate emails (#15). No database.</summary>
public class CandidateEmailTemplatesTests
{
    private static readonly CandidateEmailTemplates.Definition Rejection = CandidateEmailTemplates.Find(CandidateEmailTemplates.Rejection)!;

    [Fact]
    public void Tags_are_filled_with_or_without_spaces_and_an_unknown_one_never_reaches_the_reader() =>
        Assert.Equal("Hi Ada Ada, .", CandidateEmailTemplates.Fill(
            "Hi {{candidate_name}} {{ candidate_name }}, {{nope}}.", new Dictionary<string, string> { ["candidate_name"] = "Ada" }));

    [Fact]
    public void A_value_holding_a_tag_is_not_expanded_again() =>
        Assert.Equal("{{status}}", CandidateEmailTemplates.Fill("{{candidate_name}}",
            new Dictionary<string, string> { ["candidate_name"] = "{{status}}", ["status"] = "x" }));

    [Fact]
    public void Html_encodes_everything_keeps_line_breaks_and_links_addresses()
    {
        var html = CandidateEmailTemplates.ToHtml("Hi <b>Ada</b> & co,\nline two\n\nSee https://example.com/a?x=1&y=2.\n<script>alert(1)</script>");

        Assert.DoesNotContain("<b>", html);
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("Hi &lt;b&gt;Ada&lt;/b&gt; &amp; co,<br />line two</p>", html);
        Assert.Contains("<a href=\"https://example.com/a?x=1&amp;y=2\"", html);
        Assert.Contains("</a>.", html); // the full stop is not part of the address
        Assert.DoesNotContain("Recruitment Gorilla", html);
    }

    [Theory]
    [InlineData("https://x.test/\" onmouseover=\"alert(1)")]
    [InlineData("javascript:alert(1)")]
    public void An_address_cannot_break_out_of_its_link(string text) =>
        Assert.DoesNotMatch("(onmouseover=\"|href=\"javascript)", CandidateEmailTemplates.ToHtml(text));

    [Fact]
    public void A_subject_is_one_line_within_the_limit()
    {
        Assert.Equal("Hi Bcc: x@y.z", CandidateEmailTemplates.OneLine(" Hi\r\nBcc: x@y.z "));
        Assert.Equal(CandidateEmailTemplates.MaxSubjectLength, CandidateEmailTemplates.OneLine(new string('a', 500)).Length);
    }

    [Theory]
    [InlineData("", "body", "subject")]
    [InlineData("subject", " ", "message")]
    [InlineData("subject", "On {{interview_datetime}} and {{salary}}", "{{interview_datetime}}, {{salary}}")]
    public void Invalid_templates_say_why(string subject, string body, string mentions) =>
        Assert.Contains(mentions, CandidateEmailTemplates.Validate(Rejection, subject, body));

    [Theory]
    [InlineData("Reject", CandidateEmailTemplates.Rejection)]
    [InlineData("Not Recommended", CandidateEmailTemplates.Rejection)]
    [InlineData("Technical Assessment", CandidateEmailTemplates.TechnicalAssessment)]
    [InlineData("Interview Scheduled", CandidateEmailTemplates.InterviewInvitation)]
    [InlineData("Code Review", CandidateEmailTemplates.StatusUpdate)]
    public void Each_status_has_its_template(string status, string key) =>
        Assert.Equal(key, CandidateEmailTemplates.ForStatus(status));

    [Fact]
    public void A_candidates_calendar_invite_holds_no_address_of_the_internal_app()
    {
        var invite = new InterviewInviteDetails(7, "Ada", "Engineer", DateTime.UtcNow.AddDays(1), 45, InterviewUrl: "");
        var ics = CalendarInvite.Build(invite).Content;

        Assert.DoesNotContain("URL:", ics);
        Assert.DoesNotContain("DESCRIPTION:", ics);
        Assert.Contains("SUMMARY:Interview: Ada (Engineer)", ics);
        Assert.EndsWith("END:VEVENT\r\nEND:VCALENDAR\r\n", ics);
    }
}
