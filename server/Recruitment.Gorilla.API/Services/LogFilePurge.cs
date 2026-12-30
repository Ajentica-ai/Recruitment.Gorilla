namespace Recruitment.Gorilla.API.Services;

/// <summary>
/// Deletes rolled log files nobody has written to for <c>Logs:RetentionDays</c> days (30 by default; 0 keeps them all) (#280).
/// log4net's own limit counts the files of one day, so past days were never removed.
/// </summary>
public class LogFilePurge(IWebHostEnvironment env, IConfiguration config, ILogger<LogFilePurge> logger)
{
    private const string CurrentFile = "recruitment-gorilla.log";

    public int Run(DateTime nowUtc)
    {
        var days = config.GetValue("Logs:RetentionDays", 30);
        var folder = new DirectoryInfo(Path.Combine(env.ContentRootPath, "Logs"));
        if (days <= 0 || !folder.Exists) return 0;

        var deleted = 0;
        // Only this app's rolled files: the current name followed by a date or a number.
        foreach (var file in folder.EnumerateFiles($"{CurrentFile}*"))
        {
            if (file.Name == CurrentFile || file.LastWriteTimeUtc >= nowUtc.AddDays(-days)) continue;
            try
            {
                file.Delete();
                deleted++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Could not delete the old log file {File}.", file.Name);
            }
        }
        return deleted;
    }
}
