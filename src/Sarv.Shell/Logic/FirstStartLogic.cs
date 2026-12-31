using Sarv.Core.Listening;
using Sarv.Core.Settings;
using Sarv.Core.Teaching;

namespace Sarv.Shell.Logic;

/// <summary>The cards of the first start, in this order.</summary>
public enum FirstStep
{
    Who,
    Level,
    Ai,
    Microphone,
    Shortcut,
    Ready,
}

/// <summary>Leads through the first start. How far the student came is kept in a small file, so it can be left at any card.</summary>
internal sealed class FirstStartLogic
{
    private const string Over = "Over";

    private readonly SettingsLogic _settings;
    private readonly bool _asksForAge;

    /// <param name="asksForAge">Otherwise Sarv is taken for an adult's, and the first card does not come.</param>
    public FirstStartLogic(SettingsLogic settings, bool asksForAge)
    {
        (_settings, _asksForAge, First) = (settings, asksForAge, asksForAge ? FirstStep.Who : FirstStep.Level);
        Step = WhereItStopped();
    }

    /// <summary>The first card that comes.</summary>
    public FirstStep First { get; }

    /// <summary>Null when it is over.</summary>
    public FirstStep? Step { get; private set; }

    /// <summary>Everything has a sensible start value, except who uses it. That decides which AIs are allowed.</summary>
    public bool CanGoOn => Step is not null && (!_asksForAge || _settings.Settings.Age != AgeBand.NotAsked);

    public bool CanGoBack => Step > First && Step < FirstStep.Ready;

    public void Next()
    {
        if (!CanGoOn)
        {
            return;
        }

        if (_settings.Settings.Age == AgeBand.NotAsked)
        {
            // Not before the student goes on: after "Delete everything", nothing may be on the PC.
            _ = _settings.SetAge(AgeBand.Adult);
        }

        Step = Step == FirstStep.Ready ? null : Step + 1;
        if (Step == FirstStep.Ready)
        {
            // The last card says so, with a switch.
            _ = _settings.Change(s => s with { StartWithWindows = true });
        }

        Keep();
    }

    public void Back()
    {
        if (CanGoBack)
        {
            Step--;
            Keep();
        }
    }

    /// <summary>What to tell the student while they try the keys. When the microphone could not be used, the island says why.</summary>
    public static Text AfterTrying(TalkKeyEvent e, TeacherState state) =>
        e == TalkKeyEvent.Started ? Text.KeysHeld : state == TeacherState.Problem ? Text.TryTheKeys : Text.KeysWork;

    private FirstStep? WhereItStopped()
    {
        if (_settings.Settings.Age == AgeBand.NotAsked)
        {
            return First;
        }

        try
        {
            var saved = File.ReadAllText(_settings.Folders.FirstStart).Trim();
            return saved == Over ? null : Enum.TryParse<FirstStep>(saved, out var step) && Enum.IsDefined(step) && step >= First ? step : FirstStep.Level;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return FirstStep.Level;
        }
    }

    private void Keep()
    {
        try
        {
            Directory.CreateDirectory(_settings.Folders.Private);
            File.WriteAllText(_settings.Folders.FirstStart, Step?.ToString() ?? Over);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Then some cards come again the next time.
        }
    }
}
