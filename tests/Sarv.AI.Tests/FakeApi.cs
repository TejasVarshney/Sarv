using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sarv.AI.Tests;

/// <summary>A small web server on this PC that answers as an API in the chat format does. It answers each request as the test prepared.</summary>
internal sealed class FakeApi : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _closing = new();
    private readonly Task _serving;

    public FakeApi()
    {
        _listener.Start();
        _serving = Task.Run(ServeAsync);
    }

    public Uri Address => new($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/v1");

    public Queue<Reply> Replies { get; } = new();

    public List<Request> Requests { get; } = [];

    /// <summary>Set once the other side has closed the connection in the middle of a reply that never ends.</summary>
    public TaskCompletionSource WasLeft { get; } = new();

    public static Reply Error(int status, string body) => new(status, body, IsStream: false);

    /// <param name="ended">The reason the server gives at the end, or null when it breaks off.</param>
    public static Reply Answer(string[] pieces, string? ended = "stop", bool staysOpen = false)
    {
        var events = new List<string> { """{"id":"1","choices":[{"index":0,"delta":{"role":"assistant","content":""},"finish_reason":null}]}""" };
        events.AddRange(pieces.Select(p => "{\"id\":\"1\",\"choices\":[{\"index\":0,\"delta\":{\"content\":" + JsonSerializer.Serialize(p) + "},\"finish_reason\":null}]}"));
        var body = ": a comment that keeps it open\n\n" + string.Concat(events.Select(e => $"data: {e}\n\n"));
        if (!staysOpen && ended is not null)
        {
            body += "data: {\"id\":\"1\",\"choices\":[{\"index\":0,\"delta\":{},\"finish_reason\":\"" + ended + "\"}]}\n\ndata: {\"id\":\"1\",\"choices\":[],\"usage\":{\"total_tokens\":9}}\n\ndata: [DONE]\n\n";
        }

        return new(200, body, IsStream: true) { StaysOpen = staysOpen };
    }

    public async ValueTask DisposeAsync()
    {
        _closing.Cancel();
        await _serving;
        _listener.Stop();
        _closing.Dispose();
    }

    private async Task ServeAsync()
    {
        try
        {
            while (true)
            {
                using var client = await _listener.AcceptTcpClientAsync(_closing.Token);
                await AnswerAsync(client.GetStream());
            }
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            // The test is over.
        }
    }

    private async Task AnswerAsync(NetworkStream stream)
    {
        try
        {
            using var reader = new StreamReader(stream, Encoding.Latin1, leaveOpen: true);
            var first = await reader.ReadLineAsync(_closing.Token) ?? "";
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            while (await reader.ReadLineAsync(_closing.Token) is { Length: > 0 } line)
            {
                headers[line[..line.IndexOf(':')]] = line[(line.IndexOf(':') + 1)..].Trim();
            }

            var body = new char[headers.TryGetValue("Content-Length", out var length) ? int.Parse(length) : 0];
            if (body.Length > 0)
            {
                // Asked for nothing, it would still wait for the next bytes.
                await reader.ReadBlockAsync(body, _closing.Token);
            }

            Requests.Add(new(first, headers, Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(body))));

            var reply = Replies.TryDequeue(out var next) ? next : Error(400, "{}");
            var bytes = Encoding.UTF8.GetBytes(reply.Body);
            var head = $"HTTP/1.1 {reply.Status} X\r\nContent-Type: {(reply.IsStream ? "text/event-stream" : "application/json")}\r\nConnection: close\r\n"
                + (reply.IsStream ? "\r\n" : $"Content-Length: {bytes.Length}\r\n\r\n");
            await stream.WriteAsync(Encoding.ASCII.GetBytes(head), _closing.Token);
            await stream.WriteAsync(bytes, _closing.Token);
            if (reply.StaysOpen)
            {
                _ = await stream.ReadAtLeastAsync(new byte[1], 1, throwOnEndOfStream: false, _closing.Token);
                WasLeft.TrySetResult();
            }
        }
        catch (IOException)
        {
            WasLeft.TrySetResult();
        }
    }

    public sealed record Reply(int Status, string Body, bool IsStream)
    {
        public bool StaysOpen { get; init; }
    }

    public sealed record Request(string First, IReadOnlyDictionary<string, string> Headers, string Body)
    {
        public JsonNode Json => JsonNode.Parse(Body)!;
    }
}
