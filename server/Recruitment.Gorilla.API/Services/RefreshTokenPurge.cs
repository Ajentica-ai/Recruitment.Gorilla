using Microsoft.EntityFrameworkCore;
using Recruitment.Gorilla.API.Data;

namespace Recruitment.Gorilla.API.Services;

/// <summary>
/// Deletes refresh tokens that stopped working a while ago (#277). Every sign-in and every refresh adds a row, about four an
/// hour per open session, and nothing removed them. A token that can still be used is never touched.
/// </summary>
public class RefreshTokenPurge(AppDbContext db, IConfiguration config)
{
    /// <summary>Small enough that sign-ins never wait long on the first run, which has the whole backlog to clear.</summary>
    private const int BatchSize = 5000;

    public async Task<int> RunAsync(DateTime nowUtc, CancellationToken ct = default)
    {
        // At least a day: a zero or negative setting must not reach tokens that are still valid.
        var days = Math.Max(1, config.GetValue("Jwt:RefreshTokenRetentionDays", 30));
        var cutoff = nowUtc.AddDays(-days);

        var total = 0;
        int deleted;
        do
        {
            deleted = await db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM RefreshTokens WHERE ExpiresAt < {cutoff} OR RevokedAt < {cutoff} LIMIT {BatchSize}", ct);
            total += deleted;
        }
        while (deleted == BatchSize);
        return total;
    }
}
