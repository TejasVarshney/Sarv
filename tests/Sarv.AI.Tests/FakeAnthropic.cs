using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sarv.AI.Tests;

/// <summary>A small web server on this PC that answers as the Anthropic API does. It answers each request as the test prepared.</summary>
internal sealed class FakeAnthropic : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _closing = new();
    private readonly Task _serving;

    public FakeAnthropic()
    {
        _listener.Start();
        _serving = Task.Run(ServeAsync);
    }

    public Uri Address => new($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}");

    public Queue<Reply> Replies { get; } = new();

    public List<Request> Requests { get; } = [];

    /// <summary>Set once the other side has closed the connection in the middle of a reply that never ends.</summary>
    public TaskCompletionSource WasLeft { get; } = new();

    public static Reply Error(int status, string type, string message) =>
        new(status, $$$"""{"type":"error","error":{"type":"{{{type}}}","message":"{{{message}}}"},"request_id":"req_1"}""", IsStream: false);

    /// <param name="after">Events that come at the end, in place of the usual ones.</param>
    public static Reply Answer(string[] pieces, string stopReason = "end_turn", string? thinking = null, string[]? after = null, bool staysOpen = false)
    {
        var events = new List<string>
        {
            """{"type":"message_start","message":{"id":"msg_1","type":"message","role":"assistant","model":"claude-sonnet-5-6","content":[],"stop_reason":null,"stop_sequence":null,"stop_details":null,"container":null,"usage":{"input_tokens":10,"output_tokens":1,"cache_creation_input_tokens":0,"cache_read_input_tokens":0}}}""",
        };
        var index = 0;
        if (thinking is not null)
        {
            events.Add("""{"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":"","signature":""}}""");
            events.Add($$$"""{"type":"content_block_delta","index":0,"delta":{"type":"signature_delta","signature":"{{{thinking}}}"}}""");
            events.Add("""{"type":"content_block_stop","index":0}""");
            index = 1;
        }

        events.Add("{\"type\":\"content_block_start\",\"index\":" + index + ",\"content_block\":{\"type\":\"text\",\"text\":\"\"}}");
        events.AddRange(pieces.Select(p =>
            "{\"type\":\"content_block_delta\",\"index\":" + index + ",\"delta\":{\"type\":\"text_delta\",\"text\":" + JsonSerializer.Serialize(p) + "}}"));
        if (!staysOpen)
        {
            events.AddRange(after ??
            [
                "{\"type\":\"content_block_stop\",\"index\":" + index + "}",
                "{\"type\":\"message_delta\",\"delta\":{\"stop_reason\":\"" + stopReason + "\",\"stop_sequence\":null},\"usage\":{\"output_tokens\":9}}",
                """{"type":"message_stop"}""",
            ]);
        }

        var body = string.Concat(events.Select(e => $"event: {JsonNode.Parse(e)!["type"]}\ndata: {e}\n\n"));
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

            var reply = Replies.TryDequeue(out var next) ? next : Error(400, "invalid_request_error", "The test prepared no reply.");
            var bytes = Encoding.UTF8.GetBytes(reply.Body);
            var head = $"HTTP/1.1 {reply.Status} X\r\nContent-Type: {(reply.IsStream ? "text/event-stream" : "application/json")}\r\nretry-after-ms: 1\r\nConnection: close\r\n"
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
