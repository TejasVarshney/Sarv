namespace Sarv.Core.Settings;

/// <param name="Address">Null for one that the student types.</param>
public sealed record ApiProvider(string Name, string? Address);

/// <summary>The address and key of the student's own API. Every address has a key of its own, so none is ever sent elsewhere.</summary>
public static class ApiAccess
{
    /// <summary>All of them take the chat format that OpenAI began.</summary>
    public static IReadOnlyList<ApiProvider> Providers { get; } =
    [
        new("OpenAI", "https://api.openai.com/v1"),
        new("Google Gemini", "https://generativelanguage.googleapis.com/v1beta/openai"),
        new("Anthropic (Claude)", "https://api.anthropic.com/v1"),
        new("OpenRouter", "https://openrouter.ai/api/v1"),
        new("Groq", "https://api.groq.com/openai/v1"),
        new("Mistral", "https://api.mistral.ai/v1"),
        new("xAI (Grok)", "https://api.x.ai/v1"),
        new("On this PC (Ollama)", "http://localhost:11434/v1"),
        new("Another one", null),
    ];

    /// <summary>
    /// The address without what people copy along, or null when it is none. Questions and the key go there, so it has to be
    /// encrypted, except on this PC.
    /// </summary>
    public static Uri? Address(string typed)
    {
        const string questions = "/chat/completions";
        var text = typed.Trim().TrimEnd('/');
        text = text.EndsWith(questions, StringComparison.OrdinalIgnoreCase) ? text[..^questions.Length] : text;
        text = text.Contains("://", StringComparison.Ordinal) || text.Length == 0 ? text : "https://" + text;
        return Uri.TryCreate(text, UriKind.Absolute, out var address) && address.UserInfo.Length == 0 && address.Query.Length == 0
            && (address.Scheme == Uri.UriSchemeHttps || (address.Scheme == Uri.UriSchemeHttp && address.IsLoopback))
            ? address
            : null;
    }

    /// <summary>What the key for this address is stored under.</summary>
    public static string SecretName(Uri address) => "api-key " + address.GetLeftPart(UriPartial.Authority);
}
