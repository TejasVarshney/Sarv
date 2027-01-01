using Sarv.Core.Listening;
using Sarv.Core.Speaking;

namespace Sarv.Core.Settings;

public enum Level
{
    Grade1,
    Grade2,
    Grade3,
    Grade4,
    Grade5,
    Grade6,
    Grade7,
    Grade8,
    Grade9,
    Grade10,
    Grade11,
    Grade12,
    College,
    PhD,
}

public enum AgeBand
{
    /// <summary>The first start has not asked yet. No AI may be used until it has.</summary>
    NotAsked,
    Under13,
    From13To17,
    Adult,
}

public enum AnswerLanguage
{
    /// <summary>The language, or the mix of languages, of the question.</summary>
    AsAsked,
    English,
    Hindi,
}

public enum SpeechModel
{
    /// <summary>ggml-large-v3-turbo-q5_0.bin. Needs a graphics card to be quick.</summary>
    Exact,

    /// <summary>ggml-small-q5_1.bin. Weak at Hindi.</summary>
    Fast,
}

public sealed record AiChoice(string ConnectionId, string Model);

/// <summary>Everything the student can choose. Keys for APIs are not here, but in <see cref="ISecretStore"/>.</summary>
public sealed record SarvSettings
{
    private readonly Preferences _preferences = new([]);

    public AgeBand Age { get; init; } = AgeBand.NotAsked;

    public Level Level { get; init; } = Level.Grade9;

    public AnswerLanguage Language { get; init; } = AnswerLanguage.AsAsked;

    /// <summary>The AI for questions about the screen.</summary>
    public AiChoice Quick { get; init; } = new(ConnectionIds.ClaudeCode, "claude-sonnet-5-6");

    /// <summary>The AI for the blackboard. Null for the same as <see cref="Quick"/>.</summary>
    public AiChoice? Deep { get; init; }

    /// <summary>
    /// How the student wants every answer, in their own words and oldest first. Only the newest
    /// <see cref="Settings.Preferences.Most"/> are kept, each once and as one short line.
    /// </summary>
    public IReadOnlyList<string> Preferences
    {
        get => _preferences;
        init => _preferences = new(value);
    }

    /// <summary>Where the student's own API is, see <see cref="ApiAccess"/>.</summary>
    public string ApiAddress { get; init; } = ApiAccess.Providers[0].Address!;

    /// <summary>Null for Windows' default.</summary>
    public string? MicrophoneId { get; init; }

    public SpeechModel SpeechModel { get; init; } = SpeechModel.Exact;

    public SpeakingOptions Speaking { get; init; } = new(null, null, 1);

    public bool Muted { get; init; }

    public bool Captions { get; init; } = true;

    public TalkShortcut Shortcut { get; init; } = TalkShortcut.CtrlAlt;

    /// <summary>As #RRGGBB.</summary>
    public string PenColour { get; init; } = "#FF3B6B";

    /// <summary>A light blackboard with dark chalk, in place of the dark one.</summary>
    public bool LightBoard { get; init; }

    /// <summary>Whether pictures for the blackboard are looked for on Wikipedia, which then gets the words of the search.</summary>
    public bool Pictures { get; init; } = true;

    /// <summary>
    /// Whether drawings go along with the window and the page they are on, and fade when it is covered. Otherwise they stay
    /// on their spot of the screen until they are cleared. Not offered in the settings while it does not work well enough.
    /// </summary>
    public bool DrawingsFollow { get; init; }

    /// <summary>Off until the first start has asked.</summary>
    public bool StartWithWindows { get; init; }

    /// <summary>The AI for a question on the blackboard, or for one on the screen.</summary>
    public AiChoice Ai(bool forBoard) => forBoard ? Deep ?? Quick : Quick;
}
