using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Recruitment.Gorilla.API.Models;
using Recruitment.Gorilla.API.Services;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>Old refresh tokens are deleted, and one that still works never is (#277).</summary>
[Collection(MySqlCollection.Name)]
public class RefreshTokenPurgeTests(MySqlDatabaseFixture fixture) : DbTestBase(fixture)
{
    private static readonly DateTime Now = DateTime.UtcNow;

    private RefreshTokenPurge Purge(string? retentionDays = null) => new(Db, new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:RefreshTokenRetentionDays"] = retentionDays }).Build());

    private async Task AddAsync(string name, int expiresInDays, int? revokedDaysAgo = null)
    {
        Db.RefreshTokens.Add(new RefreshToken
        {
            TokenHash = name, Username = "1", ExpiresAt = Now.AddDays(expiresInDays),
            RevokedAt = revokedDaysAgo is int ago ? Now.AddDays(-ago) : null,
        });
        await Db.SaveChangesAsync();
    }

    private Task<List<string>> LeftAsync() => Db.RefreshTokens.OrderBy(t => t.TokenHash).Select(t => t.TokenHash).ToListAsync();

    [Fact]
    public async Task Only_tokens_that_stopped_working_long_ago_are_deleted()
    {
        await AddAsync("active", 5);
        await AddAsync("expired-lately", -29);
        await AddAsync("expired-long-ago", -31);
        await AddAsync("revoked-lately", 5, revokedDaysAgo: 29);
        await AddAsync("revoked-long-ago", 5, revokedDaysAgo: 31);

        Assert.Equal(2, await Purge().RunAsync(Now));

        Assert.Equal(["active", "expired-lately", "revoked-lately"], await LeftAsync());
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-30")]
    public async Task A_wrong_setting_never_signs_anyone_out(string days)
    {
        await AddAsync("active", 5);
        await AddAsync("expired-long-ago", -31);

        await Purge(days).RunAsync(Now);

        Assert.Equal(["active"], await LeftAsync());
    }
}
