using Microsoft.AspNetCore.SignalR;
using Recruitment.Gorilla.API.Hubs;

namespace Recruitment.Gorilla.API.Services;

/// <summary>Progress only. The parsed candidate goes back in the upload's own response, never through the hub (#274).</summary>
public record CVUploadProgressEvent(
    string BatchId,
    int FileIndex,
    int TotalFiles,
    string FileName,
    string Status, // "queued", "parsing", "completed", "error"
    double Percent,
    string? Error = null
);

public interface ICVUploadProgressNotifier
{
    Task NotifyProgressAsync(string? userId, CVUploadProgressEvent progress);
}

public class CVUploadProgressNotifier(IHubContext<CVUploadHub> hubContext, ILogger<CVUploadProgressNotifier> logger)
    : ICVUploadProgressNotifier
{
    public async Task NotifyProgressAsync(string? userId, CVUploadProgressEvent progress)
    {
        try
        {
            // Only ever to the uploader. With nobody to send it to, it is dropped rather than shown to everyone.
            if (string.IsNullOrEmpty(userId)) return;
            await hubContext.Clients.User(userId).SendAsync("OnUploadProgress", progress);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to broadcast upload progress via SignalR for file {FileIndex} of batch {BatchId}.", progress.FileIndex, progress.BatchId);
        }
    }
}
