using System.Globalization;
using Microsoft.UI.Dispatching;
using Sarv.Core.Ai;
using Sarv.Core.Listening;
using Sarv.Core.Script;
using Sarv.Core.Seeing;
using Sarv.Core.Settings;
using Sarv.Core.Teaching;
using Sarv.Fakes;
using Sarv.Shell.Island;
using Sarv.Shell.Logic;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Sarv.Shell.Testing;

/// <summary>
/// Goes through every state of the island, one every 3 seconds, with a real teacher and stand-ins for everything
/// else. Nothing is recorded, captured, saved or sent.
/// </summary>
internal sealed class Demo
{
    private static readonly TimeSpan Each = TimeSpan.FromSeconds(3);

    private readonly FakeTalkKey _key = new();
    private readonly FakeMicrophone _microphone = new(TimeProvider.System);
    private readonly FakeRecognizer _recognizer = new(TimeProvider.System);
    private readonly FakeScreenReader _screen = new();
    private readonly FakeSpeaker _speaker = new(TimeProvider.System) { Length = Each };
    private readonly FakeDrawingStage _stage = new(TimeProvider.System);
    private readonly FakeTutor _tutor = new(TimeProvider.System);
    private readonly FakeSettings _settings = new(new() { Age = AgeBand.Adult });
    private readonly Teacher _teacher;
    private readonly DispatcherQueueTimer _voice;
    private readonly DispatcherQueueTimer _next;
    private readonly (string Name, Action Do)[] _steps;
    private double _time;
    private int _at;

    public Demo(bool obeys)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "demo");
        var parts = StandIns.Make(_settings, folder) with
        {
            Key = _key, Microphone = _microphone, Recognizer = _recognizer, Screen = _screen, Speaker = _speaker, Stage = _stage, Tutor = _tutor,
        };
        App = new(parts, new(folder, folder), new(Path.Combine(folder, "log.txt"), TimeProvider.System), new RealDesktop());
        _teacher = App.Teacher;
        _steps = Steps();

        var thread = DispatcherQueue.GetForCurrentThread();
        _voice = thread.CreateTimer();
        _voice.Interval = TimeSpan.FromMilliseconds(30);
        _voice.Tick += (_, _) =>
        {
            _time += 0.03;
            _microphone.Latest?.Hear((float)Math.Abs(Math.Sin(_time * 7) * Math.Sin(_time * 1.9)));
        };
        _next = thread.CreateTimer();
        _next.Interval = Each;
        _next.Tick += (_, _) => _steps[_at++ % _steps.Length].Do();
        if (obeys)
        {
            Orders.Obey(thread, Obey);
            Console.WriteLine(App.Island.Window.Handle);
        }
        else
        {
            _next.Start();
        }
    }

    public SarvApp App { get; }

    private (string Name, Action Do)[] Steps() =>
    [
        ("dot", () =>
        {
            _voice.Stop();
            _teacher.Stop();
            _teacher.Clear();
        }),
        ("listening", () =>
        {
            _voice.Start();
            _key.Raise(TalkKeyEvent.Pressed);
            _key.Raise(TalkKeyEvent.Started);
        }),
        ("thinking", () =>
        {
            _voice.Stop();
            _tutor.Answers.Enqueue(new(
            [
                new Say("This is the nucleus."), new Circle(new(200, 200), 60, 40, null, null),
                new Say("The nucleus holds the cell's DNA, and the DNA tells every other part of the cell what to build and when to build it."),
                new Say("केंद्रक कोशिका का नियंत्रण केंद्र है।"),
            ]) { BeforeFirst = Each * 3 });
            _key.Raise(TalkKeyEvent.Released);
        }),
        ("still-thinking", () => { }),
        ("first-sentence", () => { }),
        ("second-sentence", () => { }),
        ("hindi-sentence", () => { }),
        ("drawings", () => _teacher.Stop()),
        ("drawings-hidden", () => _stage.Hidden = true),
        ("open", () =>
        {
            _stage.Hidden = false;
            App.Island.OpenOnly();
        }),
        ("without-captions", () =>
        {
            _settings.Save(_settings.Current with { Captions = false });
            _tutor.Answers.Enqueue(new([new Say("This is the nucleus.")]));
            _teacher.Ask("What is this?");
        }),
        ("nothing-heard", () =>
        {
            _settings.Save(_settings.Current with { Captions = true });
            _teacher.Clear();
            _recognizer.NextText = "";
            Talk();
        }),
        ("no-microphone", () => Fail(MicrophoneProblem.NoneConnected)),
        ("microphone-blocked", () => Fail(MicrophoneProblem.BlockedByWindows)),
        ("microphone-in-use", () => Fail(MicrophoneProblem.InUse)),
        ("speech-model-missing", () =>
        {
            (_microphone.Fail, _recognizer.NextText, _recognizer.IsMissing) = (null, "What is this?", true);
            Talk();
        }),
        ("screen-unavailable", () =>
        {
            (_recognizer.IsMissing, _screen.IsUnavailable) = (false, true);
            _teacher.Ask("What is this?");
        }),
        ("not-connected", () =>
        {
            _screen.IsUnavailable = false;
            Fail(new AiException(AiFailure.NotInstalled, ""));
        }),
        ("signed-out", () => Fail(new AiException(AiFailure.SignedOut, ""))),
        ("offline", () => Fail(new AiException(AiFailure.Offline, ""))),
        ("usage-limit", () => Fail(new AiException(AiFailure.UsageLimit, "You've used all your messages for now. Your limit resets at 3:40 pm."))),
        ("refused", () => Fail(new AiException(AiFailure.Refused, ""))),
        ("cut-short", () =>
        {
            _speaker.Length = TimeSpan.FromMilliseconds(100);
            Fail(new AiException(AiFailure.Stopped, ""), new Say("This is the"));
        }),
        ("saved", () =>
        {
            _teacher.Stop();
            App.Island.Say(new(Texts.Get(Text.Saved), CanShowFile: true));
        }),
        ("nothing-usable", () =>
        {
            _speaker.Length = Each;
            Fail(null);
        }),
        ("unknown", () => Fail(new InvalidOperationException("The connection ended in the middle of a line."))),
    ];

    private void Talk()
    {
        _key.Raise(TalkKeyEvent.Pressed);
        _key.Raise(TalkKeyEvent.Started);
        _key.Raise(TalkKeyEvent.Released);
    }

    private void Fail(MicrophoneProblem problem)
    {
        _microphone.Fail = problem;
        _key.Raise(TalkKeyEvent.Pressed);
        _key.Raise(TalkKeyEvent.Started);
    }

    private void Fail(Exception? failure, params ScriptCommand[] before)
    {
        _tutor.Answers.Enqueue(new(before, failure));
        _teacher.Ask("What is this?");
    }

    private string Obey(string order)
    {
        switch (order.Split(' '))
        {
            case ["steps"]:
                return string.Join(' ', _steps.Select(s => s.Name));
            case ["step", var name]:
                _steps.Single(s => s.Name == name).Do();
                break;
            case ["shown"]:
                var view = App.Island.View;
                return $"{view?.Kind}|{_teacher.View.State}|{_teacher.View.Problem}|{view?.Text ?? view?.Caption?.Text}|{view?.HasTextBox}|{string.Join(',', view?.Buttons.Select(b => b.Action) ?? [])}";
            case ["where"]:
                var p = App.Island.Window.PillOnScreen;
                return FormattableString.Invariant($"{p.X} {p.Y} {p.Width} {p.Height} {App.Island.Window.Pill.Corner * App.Island.Window.Scale}");
            case ["click"]:
                App.Island.Click();
                break;
            case ["more"]:
                App.Island.ShowMore();
                break;
            case ["details"]:
                return $"{App.Island.ShowsMore}";
            case ["button", var name]:
                var at = App.Island.WhereIs(Enum.Parse<IslandAction>(name));
                return FormattableString.Invariant($"{at?.X:F0} {at?.Y:F0}");
            case ["type", .. var words]:
                App.Island.Typed = string.Join(' ', words);
                break;
            case ["typed"]:
                return App.Island.Typed;
            case ["go-to", var window]:
                // As when the student clicks another window. Only the program in front may do this.
                return PInvoke.SetForegroundWindow((HWND)nint.Parse(window, CultureInfo.InvariantCulture)) ? "yes" : "no";
            case ["focused"]:
                return App.Island.Focused();
            default:
                return $"unknown: {order}";
        }

        return "done";
    }
}
