namespace Recruitment.Gorilla.API.Auth;

/// <summary>
/// Ties an access token to the password it was issued under. The token carries the moment that password was set, and works
/// only while it is still the user's current one. Comparing the token's issue time with that moment would not do: a token
/// counts whole seconds, so one issued in the same second as the change could not be judged.
/// </summary>
public static class PasswordVersion
{
    public const string Claim = "pwd_version";

    /// <summary>In microseconds, as precise as the database stores it. "0" for a password that was never changed.</summary>
    public static string Of(DateTime? passwordChangedAt) =>
        passwordChangedAt is DateTime at ? ((at - DateTime.UnixEpoch).Ticks / TimeSpan.TicksPerMicrosecond).ToString() : "0";

    /// <summary>The moment to store for a password set now, without digits the database would round away.</summary>
    public static DateTime Now()
    {
        var now = DateTime.UtcNow;
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
    }
}
