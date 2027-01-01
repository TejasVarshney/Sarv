using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.UI.Dispatching;
using Sarv.AI.ClaudeCode;
using Sarv.AI.Tutoring;
using Sarv.Board;
using Sarv.Core.Ai;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Listening;
using Sarv.Core.Script;
using Sarv.Core.Seeing;
using Sarv.Core.Settings;
using Sarv.Core.Speaking;
using Sarv.Core.Teaching;
using Sarv.Core.Tracking;
using Sarv.Fakes;
using Sarv.Shell.Island;
using Sarv.Shell.Logic;
using Sarv.Windows;

namespace Sarv.Shell.Testing;

/// <summary>
/// The whole app with its real board, voice and ears, and with times. Only the keys and the microphone are stand-ins, and,
/// unless an AI is asked live, the AI.
/// </summary>
internal sealed class TestWhole
{
    private readonly FakeTalkKey _key = new();
    private readonly FakeMicrophone _microphone = new(TimeProvider.System);
    private readonly Times _times = new();
    private readonly SarvApp _app;
    private readonly SettingsFile _settings;
    private readonly BoardStage _stage;
    private readonly WatchedBoard _board;
    private readonly WatchedTutor _tutor;
    private readonly List<double> _gaps = [];
    private object? _apart;
    private long _last;

    /// <param name="folder">For settings and the log.</param>
    /// <param name="png">What is on the student's screen when the board is to open beside the monitors, where nobody can see it. Else null.</param>
    /// <param name="model">Of Claude Code, to ask it live.</param>
    public TestWhole(string folder, string? png, string? model)
    {
        if (model is not null && png is null)
        {
            throw new InvalidOperationException("An AI gets only our own picture, never one of the screen.");
        }

        var folders = new SarvFolders(Path.Combine(folder, "private"), Path.Combine(folder, "saved"));
        var settings = _settings = new SettingsFile(folders.Settings);
        settings.Save(new() { Age = AgeBand.Adult, Quick = new(ConnectionIds.ClaudeCode, model ?? "nobody is asked") });
        var primary = Monitors.All().Single(m => m.IsPrimary);
        var beside = Apart.Beside(primary);
        var keeper = KeptBoards.In(folders, settings);
        var stage = new BoardStage(DispatcherQueue.GetForCurrentThread(), settings, TimeProvider.System)
        {
            Words = KeptBoards.Words, Keeper = keeper, Exports = KeptBoards.ExportsTo(folders),
            AsksForFront = png is null,
            WindowMade = window =>
            {
                OutOfPictures.LetIn(window);
                _apart = png is null ? null : new Apart(Texts.Get(Text.BoardTitle), beside);
            },
        };
        _stage = stage;
        stage.Painted += () =>
        {
            var now = Stopwatch.GetTimestamp();
            lock (_gaps)
            {
                _gaps.Add(Stopwatch.GetElapsedTime(_last, now).TotalMilliseconds);
            }

            _last = now;
        };
        _board = new(stage, _times);
        var made = Parts.Real(folders, settings, _board, _key, _microphone);
        ITutor tutor = model is null ? new CannedTutor() : new Tutor([new ClaudeCodeConnection(folders.Private)], settings);
        _tutor = new(tutor, _times);
        _app = new(made with
        {
            Tutor = _tutor, Speaker = new WatchedSpeaker(made.Speaker, _times), GetBoardReady = stage.GetReadyAsync,
            ShowBoards = stage.OpenListAsync, KeepBoards = stage.SaveAsync, ForgetBoards = stage.ForgetAsync,
            Screen = png is null ? made.Screen : new OnePicture(File.ReadAllBytes(png), beside),
        }, folders, Log(folders), new RealDesktop());
        keeper.Failed += _app.SayBoardIsNotKept;
        stage.Exported += _app.SayExported;
        _app.Teacher.BoardOpened += (by, _) => _times.Note($"opened-{by}");
        Orders.Obey(DispatcherQueue.GetForCurrentThread(), Obey);
        Console.WriteLine("ready");
    }

    private static AppLog Log(SarvFolders folders)
    {
        var log = new AppLog(folders.Log, TimeProvider.System);
        Trace.Listeners.Add(log);
        return log;
    }

    private string Obey(string line)
    {
        var (order, rest) = line.IndexOf(' ') is > 0 and var space ? (line[..space], line[(space + 1)..]) : (line, "");
        switch (order)
        {
            case "talk":
                Talk(Samples(rest));
                break;
            case "ask":
                _times.Begin();
                _app.Teacher.Ask(rest);
                break;
            case "times":
                return _times.ToString();
            case "escape":
                _key.Escape();
                break;
            case "watches-escape":
                return $"{_key.WatchEscape}";
            case "close-board":
                _board.Close();
                break;
            case "open-board":
                _times.Begin();
                _app.Teacher.OpenBoard();
                break;
            case "board":
                return $"{_board.IsOpen} {_board.Sight.Blocks.Count} {_board.Sight.Talk.Count}";
            case "mute":
                _settings.Save(_settings.Current with { Muted = true });
                break;
            case "wish":
                // One that was kept earlier.
                _settings.Save(_settings.Current with { Preferences = [.. _settings.Current.Preferences, rest] });
                break;
            case "frames":
                // The time between all frames since the last call, in ms. The board rests in between, which is no gap.
                lock (_gaps)
                {
                    var gaps = string.Join(' ', _gaps.Skip(1).Where(g => g < 200).Select(g => g.ToString("F2", CultureInfo.InvariantCulture)));
                    _gaps.Clear();
                    return gaps;
                }

            case "look":
                // From the top of this page, the first is 1, and from so far away that all of it is in sight.
                _stage.View.Zoom(0.0001, default);
                _stage.View.Zoom(1.6, new(_stage.Current.State.Page.Width / 2, 0));
                _stage.View.Pan(0, -_stage.View.ToWindow(new(0, (int.Parse(rest) - 1) * _stage.Current.State.Page.Height)).Y);
                break;
            case "tell":
                // All that is on the board, all that was said there, and how the student wants every answer.
                File.WriteAllLines(rest, [
                    .. _board.Sight.Blocks.Select(b => $"{b.Id} {ScriptWriter.Line(b.Content)}"), "",
                    .. _board.Sight.Talk.Select(t => $"{(t.IsStudent ? "Student" : "AI")}: {t.Text}"), "",
                    .. _settings.Current.Preferences]);
                break;
            case "sent":
                // The picture that went to the AI with the last question, and whether it was asked for the board.
                File.WriteAllBytes(rest, _tutor.Last!.Picture.Image.Png);
                return $"{_tutor.Last.Board is not null}";
            case "pill":
                var p = _app.Island.Window.PillOnScreen;
                return FormattableString.Invariant($"{p.X} {p.Y} {p.Width} {p.Height}");
            default:
                return TestApp.Obey(_app, null!, line);
        }

        return "done";
    }

    private async void Talk(float[] samples)
    {
        _times.Begin();
        _microphone.NextSound = samples;
        _key.Raise(TalkKeyEvent.Pressed);
        await Task.Delay(200);
        _key.Raise(TalkKeyEvent.Started);
        await Task.Delay(TimeSpan.FromSeconds(samples.Length / 16000.0));
        _times.Begin();
        _key.Raise(TalkKeyEvent.Released);
    }

    /// <summary>16-bit samples, one channel, 16,000 a second.</summary>
    private static float[] Samples(string file)
    {
        var bytes = File.ReadAllBytes(file);
        var data = bytes.AsSpan().IndexOf("data"u8) + 8;
        var samples = new float[(bytes.Length - data) / 2];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(data + (i * 2))) / 32768f;
        }

        return samples;
    }

    /// <summary>What happened when, in ms since the key was let go.</summary>
    private sealed class Times
    {
        private readonly Lock _gate = new();
        private readonly List<string> _all = [];
        private long _from;

        public void Begin()
        {
            lock (_gate)
            {
                _all.Clear();
                _from = Stopwatch.GetTimestamp();
            }
        }

        public void Note(string what)
        {
            lock (_gate)
            {
                _all.Add(FormattableString.Invariant($"{what}={Stopwatch.GetElapsedTime(_from).TotalMilliseconds:F0}"));
            }
        }

        public override string ToString()
        {
            lock (_gate)
            {
                return string.Join(' ', _all);
            }
        }
    }

    private sealed class WatchedTutor(ITutor inner, Times times) : ITutor
    {
        public TutorQuestion? Last { get; private set; }

        public Task PrepareAsync(bool forBoard, CancellationToken ct) => inner.PrepareAsync(forBoard, ct);

        public async IAsyncEnumerable<ScriptCommand> AskAsync(TutorQuestion question, [EnumeratorCancellation] CancellationToken ct)
        {
            Last = question;
            times.Note(question.Board is null ? "asked-quick" : "asked-deep");
            await foreach (var command in inner.AskAsync(question, ct))
            {
                times.Note($"line-{command.GetType().Name}");
                yield return command;
            }
        }

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    private sealed class WatchedSpeaker(ISpeaker inner, Times times) : ISpeaker
    {
        public IReadOnlyList<VoiceInfo> Voices => inner.Voices;

        public bool CanSpeak(string text) => inner.CanSpeak(text);

        public void Prepare() => inner.Prepare();

        public async Task<ISpokenSentence> PrepareAsync(string text, SpeakingOptions options, CancellationToken ct)
        {
            var made = await inner.PrepareAsync(text, options, ct);
            times.Note("voiced");
            return new Sentence(made, times);
        }

        public void Dispose() => inner.Dispose();

        private sealed class Sentence(ISpokenSentence inner, Times times) : ISpokenSentence
        {
            public TimeSpan Length => inner.Length;

            public Task PlayAsync(Action started, CancellationToken ct)
            {
                times.Note("play");
                return inner.PlayAsync(() =>
                {
                    times.Note("sound");
                    started();
                }, ct);
            }

            public void Dispose() => inner.Dispose();
        }
    }

    /// <summary>Writes down when the first ink of each block is there.</summary>
    private sealed class WatchedBoard : IBoardStage
    {
        private readonly BoardStage _inner;
        private readonly Times _times;
        private int _before = -1;

        public WatchedBoard(BoardStage inner, Times times)
        {
            (_inner, _times) = (inner, times);
            inner.Painted += () =>
            {
                var before = Volatile.Read(ref _before);
                if (before >= 0 && inner.IsOpen && inner.Sight.Blocks.Count > before && Interlocked.Exchange(ref _before, -1) >= 0)
                {
                    times.Note("ink");
                }
            };
        }

        public event Action? Changed
        {
            add => _inner.Changed += value;
            remove => _inner.Changed -= value;
        }

        public bool IsOpen => _inner.IsOpen;

        public MonitorInfo? Monitor => _inner.Monitor;

        public BoardSight Sight => _inner.Sight;

        public bool OwnsEscape => _inner.OwnsEscape;

        public bool IsComposing => _inner.IsComposing;

        public bool CanKeepScreen => _inner.CanKeepScreen;

        public ScreenPicture? OpenedFrom => _inner.OpenedFrom;

        public Func<Task>? EndsAnswer
        {
            set => _inner.EndsAnswer = value;
        }

        public Task OpenAsync(MonitorInfo monitor, ScreenPicture? from, CancellationToken ct)
        {
            _times.Note("open");
            return _inner.OpenAsync(monitor, from, ct);
        }

        public void KeepScreen() => _inner.KeepScreen();

        public Task WriteAsync(Guid answer, ScriptCommand command, CancellationToken ct)
        {
            _times.Note($"write-{command.GetType().Name}");
            Volatile.Write(ref _before, _inner.Sight.Blocks.Count);
            return _inner.WriteAsync(answer, command, ct);
        }

        public void AddTalk(TalkLine line) => _inner.AddTalk(line);

        public void Undo() => _inner.Undo();

        public void StartNew() => _inner.StartNew();

        public bool Escape() => _inner.Escape();

        public void ComeToFront() => _inner.ComeToFront();

        public void Close() => _inner.Close();

        public void Dispose() => _inner.Dispose();
    }

    /// <summary>The same picture for every question. Nothing of the real screen is read.</summary>
    private sealed class OnePicture(byte[] png, MonitorInfo monitor) : IScreenReader
    {
        public void Prepare()
        {
        }

        public MonitorInfo PointedAt() => monitor;

        public Task<ScreenPicture> TakeAsync(CancellationToken ct) => TakeAsync(monitor, ct);

        public Task<ScreenPicture> TakeAsync(MonitorInfo wanted, CancellationToken ct)
        {
            var map = PixelMap.For(wanted);
            return Task.FromResult(new ScreenPicture(new(png, map.ImageWidth, map.ImageHeight), map, wanted, new GrayFrame(new byte[1], 1, 1), [], Task.FromResult(png)));
        }

        public void Dispose()
        {
        }
    }

    /// <summary>Answers about as fast as an AI does. Nothing is sent.</summary>
    private sealed class CannedTutor : ITutor
    {
        private static readonly ScriptCommand[] Lesson =
        [
            new Say("Every living thing is made of cells."),
            new BoardText(BoardTextKind.Heading, "Cells"),
            new Say("Here is what you find inside one."),
            new Sketch(420, 260,
            [
                new Box(new(20, 30, 300, 200), false, "Cell wall", null), new Circle(new(110, 130), 42, 38, "Nucleus", null),
                new Circle(new(230, 160), 60, 45, "Vacuole", null),
            ]),
            new Say("The nucleus tells the rest what to do."),
            new Formula(@"\frac{a}{b}", null),
            new Say("And this is its name in Hindi."),
            new BoardText(BoardTextKind.Note, "केंद्रक"),
        ];

        public Task PrepareAsync(bool forBoard, CancellationToken ct) => Task.CompletedTask;

        public async IAsyncEnumerable<ScriptCommand> AskAsync(TutorQuestion question, [EnumeratorCancellation] CancellationToken ct)
        {
            await Task.Delay(1500, ct);
            if (question.Board is null)
            {
                yield return new OpenBoard();
                yield break;
            }

            ScriptCommand[] answer = question.Text switch
            {
                "Make the notes shorter." => [new Say("Here it is in fewer words."), new Change("b1", new BoardText(BoardTextKind.Heading, "Cell")), new Change("b2", new Sketch(420, 260, [new Circle(new(110, 130), 42, 38, "Nucleus", null)])),
                    new Change("b99", Lesson[1])],
                "I always want examples from cricket." => [new Say("From now on, with cricket."), new Prefer("examples from cricket")],
                _ => Lesson,
            };
            foreach (var command in answer)
            {
                yield return command;
                await Task.Delay(120, ct);
            }
        }

        public ValueTask DisposeAsync() => default;
    }
}
