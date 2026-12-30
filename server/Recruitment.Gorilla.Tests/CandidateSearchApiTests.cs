using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>
/// Full-text search over CVs (#14) through the real API. It has to be an integration test: InnoDB adds rows to a
/// full-text index at commit, so the rolled-back transactions of <see cref="DbTestBase"/> would never find anything.
/// Every CV text carries a word unique to its test, so tests do not see each other's candidates.
/// </summary>
[Collection(ApiCollection.Name)]
public class CandidateSearchApiTests(ApiFixture fx)
{
    private static string Unique() => "zq" + Guid.NewGuid().ToString("N")[..12];

    private async Task<HashSet<int>> Search(string text, string? email = null)
    {
        var token = await fx.LoginAsync(email ?? fx.AdminEmail);
        var resp = await fx.SendAsync(HttpMethod.Get, $"/api/candidates?pageSize=200&search={Uri.EscapeDataString(text)}", token);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetInt32()).ToHashSet();
    }

    [Fact]
    public async Task Words_phrases_and_operators_select_the_right_cvs()
    {
        var tag = Unique();
        var react = await fx.NewCandidateWithCvAsync(fx.AdminId, $"{tag} Senior React developer.\nMachine\nlearning at Acme.");
        var vue = await fx.NewCandidateWithCvAsync(fx.AdminId, $"{tag} Vue developer. Learning about every machine.");
        var both = await fx.NewCandidateWithCvAsync(fx.AdminId, $"{tag} React and Vue engineer.");

        Assert.Equal([react, vue, both], await Search(tag));
        Assert.Equal([react, both], await Search($"{tag} react"));
        Assert.Equal([both], await Search($"{tag} react vue"));
        Assert.Equal([react, vue, both], await Search($"{tag} (react OR vue)"));
        Assert.Equal([react], await Search($"{tag} react -vue"));
        Assert.Equal([react], await Search($"{tag} \"machine learning\""));
        Assert.Equal([react, vue], await Search($"{tag} develop")); // the beginning of a word
        Assert.Empty(await Search($"{tag} cobol"));
    }

    [Fact]
    public async Task Short_and_symbol_terms_match_as_whole_words()
    {
        var tag = Unique();
        var go = await fx.NewCandidateWithCvAsync(fx.AdminId, $"{tag} Languages: Go, C++");
        var google = await fx.NewCandidateWithCvAsync(fx.AdminId, $"{tag} Worked at Google with Django and C#.");
        var node = await fx.NewCandidateWithCvAsync(fx.AdminId, $"{tag} Built APIs in Node.js as head of platform");

        Assert.Equal([go], await Search($"{tag} Go"));
        Assert.Equal([go], await Search($"{tag} C++"));
        Assert.Equal([google], await Search($"{tag} c#"));
        Assert.Empty(await Search($"{tag} C"));
        Assert.Equal([go, google, node], await Search($"{tag} Pe")); // still finds a name by its first letters
        Assert.Equal([node], await Search($"{tag} node.js"));
        Assert.Equal([node], await Search($"{tag} \"head of platform\""));
        Assert.Equal([google, node], await Search($"{tag} NOT Go"));
    }

    [Fact]
    public async Task Skills_and_summary_are_searched_and_a_candidate_without_any_text_is_not_lost_by_NOT()
    {
        var tag = Unique();
        var skilled = await fx.NewCandidateWithCvAsync(fx.AdminId, null, skills: $"{tag} Kubernetes, C#");
        var summary = await fx.NewCandidateWithCvAsync(fx.AdminId, null, summary: $"{tag} platform lead");
        var bare = await fx.NewCandidateAsync(fx.AdminId, email: $"{tag}@test.local");

        Assert.Equal([skilled], await Search($"{tag} kubernetes"));
        Assert.Equal([skilled], await Search($"{tag} C#"));
        Assert.Equal([summary], await Search($"{tag} platform"));
        Assert.Equal([summary, bare], await Search($"{tag} -kubernetes"));
        Assert.Equal([summary, bare], await Search($"{tag} -C#"));
    }

    [Theory]
    [InlineData("%")]
    [InlineData("+react* ~\"@5 ><")]
    [InlineData("[a-")]
    [InlineData("\\")]
    [InlineData("a\\Qb(?<x")]
    [InlineData("' OR 1=1 --")]
    public async Task Special_characters_never_break_the_search(string text) => await Search(text);

    [Fact]
    public async Task A_recruiter_does_not_find_another_users_candidate_by_its_cv()
    {
        var tag = Unique();
        var admins = await fx.NewCandidateWithCvAsync(fx.AdminId, $"{tag} Rust");
        var own = await fx.NewCandidateWithCvAsync(fx.RecruiterId, $"{tag} Rust");

        Assert.Equal([admins, own], await Search($"{tag} rust"));
        Assert.Equal([own], await Search($"{tag} rust", fx.RecruiterEmail));
        Assert.DoesNotContain(admins, await Search($"{tag} OR rust", fx.RecruiterEmail)); // OR stays inside the scope
    }

    [Fact]
    public async Task Text_endpoint_follows_the_cv_files_access_rule()
    {
        var tag = Unique();
        var id = await fx.NewCandidateWithCvAsync(fx.AdminId, $"{tag} text");
        var fileId = await fx.CvFileIdAsync(id);
        var url = $"/api/candidates/{id}/cv/{fileId}/text";

        var ok = await fx.SendAsync(HttpMethod.Get, url, await fx.LoginAsync(fx.AdminEmail));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Contains(tag, await ok.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Unauthorized, (await fx.SendAsync(HttpMethod.Get, url, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await fx.SendAsync(HttpMethod.Get, url, await fx.LoginAsync(fx.RecruiterEmail))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await fx.SendAsync(HttpMethod.Get, url, await fx.LoginAsync(fx.InterviewerEmail))).StatusCode);

        // A file id belonging to someone else's candidate does not leak through an accessible one.
        var other = await fx.NewCandidateWithCvAsync(fx.RecruiterId, "mine");
        Assert.Equal(HttpStatusCode.NotFound,
            (await fx.SendAsync(HttpMethod.Get, $"/api/candidates/{other}/cv/{fileId}/text", await fx.LoginAsync(fx.RecruiterEmail))).StatusCode);
    }

    [Fact]
    public async Task An_uploaded_cv_is_searchable_once_its_draft_is_approved()
    {
        var tag = Unique();
        var token = await fx.LoginAsync(fx.AdminEmail);
        var file = new ByteArrayContent(ApiFixture.MinimalPdf($"Jane Doe {tag}@example.com Senior engineer building warehouse robots"));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        var upload = await fx.SendMultipartAsync("/api/cvupload", token, new MultipartFormDataContent
        {
            { file, "file", "jane-doe.pdf" },
            { new StringContent(fx.RoleId.ToString()), "roleAppliedOptionId" },
        });
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        using var draft = JsonDocument.Parse(await upload.Content.ReadAsStringAsync());
        fx.DeleteStoredUpload(draft.RootElement.GetProperty("storedFileName").GetString()!);
        var draftId = draft.RootElement.GetProperty("id").GetInt32();

        var approve = await fx.SendAsync(HttpMethod.Post, $"/api/candidate-drafts/{draftId}/approve", token, new { fullName = "Jane Doe" });
        Assert.True(approve.IsSuccessStatusCode, await approve.Content.ReadAsStringAsync());

        Assert.Single(await Search($"{tag} \"warehouse robots\""));
    }
}
