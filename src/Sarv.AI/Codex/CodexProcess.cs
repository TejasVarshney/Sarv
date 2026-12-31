using System.Text.Encodings.Web;
using System.Text.Json;
using Sarv.AI.Programs;
using Sarv.Core.Ai;

namespace Sarv.AI.Codex;

/// <summary>
/// A running "codex app-server". It takes requests and gives replies and news, one JSON object per line. Only one
/// caller at a time may use it.
/// </summary>
internal sealed class CodexProcess(IJsonLineProcess process) : IAsyncDisposable
{
    private static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly ReadProcess<CodexMessage> _codex = new(process, CodexMessage.Read);
    private int _lastRequest;

    public bool HasEnded => _codex.HasEnded;

    /// <summary>Has to come before anything else.</summary>
    /// <returns>What Codex says about itself.</returns>
    public async Task<JsonElement> OpenAsync(CancellationToken ct)
    {
        var version = typeof(CodexProcess).Assembly.GetName().Version?.ToString(3) ?? "1";

        // Keeping the student's own settings out is only possible with what Codex calls its experimental interface.
        var about = await AskAsync(
            "initialize", new { clientInfo = new { name = "sarv", version }, capabilities = new { experimentalApi = true } }, ct);
        await WriteAsync(new { method = "initialized" }, ct);
        return about;
    }

    /// <summary>Sends a request and waits for its reply. News that comes before it is dropped.</summary>
    /// <exception cref="AiException">Codex refused, or ended.</exception>
    public async Task<JsonElement> AskAsync(string method, object parameters, CancellationToken ct)
    {
        var id = await SendAsync(method, parameters, ct);
        while (true)
        {
            switch (await NextAsync(ct))
            {
                case CodexMessage.Reply reply when reply.Id == id:
                    return reply.Error is null ? reply.Result : throw new AiException(AiFailure.Unknown, reply.Error);
                case null:
                    throw await EndedAsync();
            }
        }
    }

    /// <summary>Sends a request without waiting for its reply.</summary>
    /// <returns>The number its reply will carry.</returns>
    /// <exception cref="IOException">It has ended.</exception>
    public async Task<int> SendAsync(string method, object parameters, CancellationToken ct)
    {
        var id = ++_lastRequest;
        await WriteAsync(new { id, method, @params = parameters }, ct);
        return id;
    }

    /// <summary>The next message, or null when the process has ended.</summary>
    public async Task<CodexMessage?> NextAsync(CancellationToken ct)
    {
        while (true)
        {
            var message = await _codex.NextAsync(ct);
            if (message is not CodexMessage.Request request)
            {
                return message;
            }

            await _codex.Process.WriteAsync(Refusal(request), CancellationToken.None).WaitAsync(ct);
        }
    }

    public async Task<AiException> EndedAsync() => new(AiFailure.Unknown, $"Codex stopped by itself. {await _codex.WhyItEndedAsync()}".Trim());

    public ValueTask DisposeAsync() => _codex.DisposeAsync();

    /// <summary>It answers; it does not act. Each kind of request has its own way to say no, after which the answer goes on.</summary>
    private static string Refusal(CodexMessage.Request request)
    {
        var no = request.Method switch
        {
            "item/commandExecution/requestApproval" or "item/fileChange/requestApproval" => """{"decision":"decline"}""",
            "execCommandApproval" or "applyPatchApproval" => """{"decision":{"denied":{"rejection":"Not allowed."}}}""",
            "item/permissions/requestApproval" => """{"permissions":{}}""",
            "item/tool/requestUserInput" => """{"answers":{}}""",
            "mcpServer/elicitation/request" => """{"action":"decline"}""",
            "item/tool/call" => """{"contentItems":[],"success":false}""",
            _ => null,
        };
        return no is null
            ? "{\"id\":" + request.Id + ",\"error\":{\"code\":-32601,\"message\":\"Not supported.\"}}"
            : "{\"id\":" + request.Id + ",\"result\":" + no + "}";
    }

    private Task WriteAsync(object message, CancellationToken ct) =>
        _codex.Process.WriteAsync(JsonSerializer.Serialize(message, Plain), CancellationToken.None).WaitAsync(ct);
}
