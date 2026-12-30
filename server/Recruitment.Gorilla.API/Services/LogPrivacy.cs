using System.Text.RegularExpressions;
using log4net.Core;
using log4net.Layout;

namespace Recruitment.Gorilla.API.Services;

/// <summary>
/// Keeps email addresses out of the log files (#280). Log an id where there is one; where there is not, log
/// <see cref="MaskEmail"/>. The people behind the ids are in the audit log and the database, which have access control.
/// </summary>
public static partial class LogPrivacy
{
    [GeneratedRegex(@"[A-Za-z0-9._%+'-]+@(?=[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)+)")]
    private static partial Regex LocalPart();

    /// <summary><c>jane@example.com</c> becomes <c>j***@example.com</c>: enough to tell two apart, not enough to write to.</summary>
    public static string MaskEmail(string? email)
    {
        var at = email?.LastIndexOf('@') ?? -1;
        return at > 0 ? $"{email![0]}***{email[at..]}" : "***";
    }

    /// <summary>Masks every address inside a longer text.</summary>
    public static string MaskEmails(string text) =>
        text.Contains('@') ? LocalPart().Replace(text, m => $"{m.Value[0]}***@") : text;
}

/// <summary>
/// The layout log4net.config uses: a pattern layout that masks addresses in the finished line, exception included. A mail
/// server's refusal quotes the recipient, and no call site can prevent that.
/// </summary>
public class MaskedPatternLayout : PatternLayout
{
    // The pattern ends in %exception, so the appender must not add the unmasked one itself.
    public override void ActivateOptions()
    {
        base.ActivateOptions();
        IgnoresException = false;
    }

    public override void Format(TextWriter writer, LoggingEvent loggingEvent)
    {
        using var line = new StringWriter();
        base.Format(line, loggingEvent);
        writer.Write(LogPrivacy.MaskEmails(line.ToString()));
    }
}
