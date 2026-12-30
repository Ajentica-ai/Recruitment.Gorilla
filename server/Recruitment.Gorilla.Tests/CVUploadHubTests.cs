using System.Net;
using System.Net.WebSockets;
using System.Text;
using Recruitment.Gorilla.Tests.Infrastructure;

namespace Recruitment.Gorilla.Tests;

/// <summary>Upload progress reaches the person uploading and nobody else, and carries no candidate data (#274).</summary>
[Collection(ApiCollection.Name)]
public class CVUploadHubTests(ApiFixture fx)
{
    private const char End = '\u001e'; // ends every message in SignalR's JSON protocol

    /// <summary>A hub connection speaking the JSON protocol directly, collecting everything the server sends.</summary>
    private sealed class HubClient : IAsyncDisposable
    {
        private readonly WebSocket _socket;
        private readonly StringBuilder _received = new();
        private readonly Task _reading;

        private HubClient(WebSocket socket)
        {
            _socket = socket;
            _reading = ReadAsync();
        }

        public static async Task<HubClient> ConnectAsync(ApiFixture fx, string token)
        {
            var client = new HubClient(await fx.ConnectWebSocketAsync($"/hubs/cv-upload?access_token={token}"));
            await client.SendAsync("""{"protocol":"json","version":1}""");
            await client.WaitForAsync("{}"); // the handshake reply
            return client;
        }

        public string Received { get { lock (_received) return _received.ToString(); } }

        public Task SendAsync(string message) =>
            _socket.SendAsync(Encoding.UTF8.GetBytes(message + End), WebSocketMessageType.Text, true, CancellationToken.None);

        public async Task WaitForAsync(string text)
        {
            for (var i = 0; i < 100 && !Received.Contains(text); i++) await Task.Delay(50);
            Assert.Contains(text, Received);
        }

        private async Task ReadAsync()
        {
            var buffer = new byte[16 * 1024];
            try
            {
                while (true)
                {
                    var result = await _socket.ReceiveAsync(buffer, CancellationToken.None);
                    if (result.MessageType == WebSocketMessageType.Close) return;
                    lock (_received) _received.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                }
            }
            catch (Exception) { /* the socket was closed under it */ }
        }

        public async ValueTask DisposeAsync()
        {
            _socket.Abort();
            _socket.Dispose();
            await _reading;
        }
    }

    private async Task UploadAsync(string batchId, string token)
    {
        var response = await fx.SendMultipartAsync("/api/cvupload", token, new MultipartFormDataContent
        {
            { new ByteArrayContent(ApiFixture.MinimalPdf($"secret.person@example.com {Guid.NewGuid()}")), "file", "cv.pdf" },
            { new StringContent(fx.RoleId.ToString()), "roleAppliedOptionId" },
            { new StringContent(batchId), "batchId" },
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        fx.DeleteStoredUpload(doc.RootElement.GetProperty("storedFileName").GetString()!);
    }

    [Fact]
    public async Task Only_the_uploader_gets_progress_even_when_someone_else_asks_for_the_batch()
    {
        var admin = await fx.LoginAsync(fx.AdminEmail);
        await using var uploader = await HubClient.ConnectAsync(fx, admin);
        await using var other = await HubClient.ConnectAsync(fx, await fx.LoginAsync(fx.InterviewerEmail));
        var batchId = $"batch_{Guid.NewGuid():N}";

        // What the page used to send, and what an eavesdropper could. The reply proves the server handled it.
        await other.SendAsync($$"""{"type":1,"invocationId":"1","target":"JoinBatchGroup","arguments":["{{batchId}}"]}""");
        await other.WaitForAsync("\"invocationId\":\"1\"");

        await UploadAsync(batchId, admin);

        await uploader.WaitForAsync("\"completed\"");
        Assert.Contains(batchId, uploader.Received);
        Assert.DoesNotContain("secret.person", uploader.Received);

        // Both were sent by now if they were going to be: a second upload by the same person has come through as well.
        var second = $"batch_{Guid.NewGuid():N}";
        await UploadAsync(second, admin);
        await uploader.WaitForAsync(second);
        Assert.DoesNotContain("OnUploadProgress", other.Received);
    }
}
