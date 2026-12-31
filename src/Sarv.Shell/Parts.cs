using Sarv.Core.Listening;
using Sarv.Core.Scenes;
using Sarv.Core.Seeing;
using Sarv.Core.Settings;
using Sarv.Core.Speaking;
using Sarv.Core.Teaching;
using Sarv.Fakes;
using Sarv.Shell.Logic;

namespace Sarv.Shell;

/// <summary>Everything the app is made of. It belongs to whoever made it.</summary>
internal sealed record Parts(
    ITalkKey Key, IMicrophone Microphone, ISpeechRecognizer Recognizer, IScreenReader Screen, IElementFinder Elements, ISpeaker Speaker,
    IDrawingStage Stage, ITutor Tutor, ISettingsStore Settings, ISecretStore Secrets, IAiChecks Checks) : IAsyncDisposable
{
    /// <summary>
    /// Stand-ins for everything but the settings, until the real parts are on main (part B). Nothing is recorded,
    /// captured or sent.
    /// </summary>
    public static Parts StandIns(ISettingsStore settings)
    {
        var time = TimeProvider.System;
        return new(
            new FakeTalkKey(), new FakeMicrophone(time), new FakeRecognizer(time), new FakeScreenReader(), new FakeElementFinder(), new FakeSpeaker(time),
            new FakeDrawingStage(time), new FakeTutor(time), settings, new FakeSecretStore(), new FakeAiChecks());
    }

    /// <param name="gate">What stands before the tutor.</param>
    public Teacher MakeTeacher(TutorGate gate) =>
        new(new(Key, Microphone, Recognizer, Screen, Elements, Speaker, Stage, gate, Settings, TimeProvider.System));

    public async ValueTask DisposeAsync()
    {
        Key.Dispose();
        Stage.Dispose();
        Screen.Dispose();
        Speaker.Dispose();
        await Tutor.DisposeAsync();
        await Recognizer.DisposeAsync();
    }
}
