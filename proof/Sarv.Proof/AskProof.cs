using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using Sarv.AI.ClaudeCode;
using Sarv.Core.Ai;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Ink;
using Sarv.Overlay;
using Sarv.Windows;
using Vortice.Direct2D1;

namespace Sarv.Proof;

/// <summary>Times everything between letting go of the key and the first line of the answer.</summary>
internal static class AskProof
{
    private const string SpeechModel = "ggml-large-v3-turbo-q5_0.bin";

    public static readonly (string Name, string Text)[] Questions =
    [
        ("q1-english", "What does the nucleus do?"),
        ("q2-hindi", "कोशिका भित्ति क्या काम करती है?"),
        ("q3-mixed", "Chloroplast क्या होता है? Show me where it is."),
        ("q4-english", "Where is the vacuole, and why is it so big?"),
        ("q5-hindi", "माइटोकॉन्ड्रिया कहाँ है और क्या करता है?"),
    ];

    private sealed record Timing(string Name, double? Text, double Picture, double? FirstText, double? FirstCommand, double? FirstStroke);

    public static string Tools => Path.GetDirectoryName(Environment.GetEnvironmentVariable("SARV_MODELS")!)!;

    /// <summary>Claude Code must see what it would on a student's PC, not the session that may have started this proof.</summary>
    public static void ForgetCallingSession()
    {
        foreach (var name in Environment.GetEnvironmentVariables().Keys.Cast<string>())
        {
            if (name.StartsWith("CLAUDE", StringComparison.OrdinalIgnoreCase) || name.StartsWith("ANTHROPIC", StringComparison.OrdinalIgnoreCase))
            {
                Environment.SetEnvironmentVariable(name, null);
            }
        }
    }

    public static async Task<int> Run(string model, bool typed)
    {
        ForgetCallingSession();

        var recordings = typed ? [] : SpeechProof.Recordings();
        if (!typed && recordings.Count == 0)
        {
            Console.WriteLine("There are no recordings yet. Run speech --record first, or add --typed.");
            return 2;
        }

        var connection = new ClaudeCodeConnection(Path.Combine(Tools, "app-data"));
        var status = await connection.CheckAsync(default);
        Report.Info("claude code", $"{(status.Ready ? "ready" : status.Problem)}: {status.Detail}");
        if (!status.Ready)
        {
            return 1;
        }

        if (TestPictureFile() is not { } expected)
        {
            return 1;
        }

        // Everything the app would have ready while it waits in the background.
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        var map = PixelMap.For(monitor);
        await using var recognizer = typed ? null : new WhisperRecognizer(SpeechProof.ModelPath(SpeechModel));
        if (recognizer is not null)
        {
            await recognizer.WarmUpAsync(default);
        }

        await using var conversation = await connection.StartAsync(new(Instructions(map), model), default);
        using var window = new TestWindow.Remote(TestPicture.PlantCell);
        Thread.Sleep(700);
        using var stage = new Stage(monitor);
        using var capture = new ScreenCapture(m => new GraphicsCaptureFrameSource(m));
        capture.Capture(monitor);

        var timings = new List<Timing>();
        int circles = 0, right = 0;
        var asked = typed ? [.. Questions.Select(t => (t.Name, Array.Empty<float>()))] : recordings;
        foreach (var (name, samples) in asked)
        {
            stage.Clear();
            var clock = Stopwatch.StartNew(); // the key is released

            double? textAt = null;
            var hearing = recognizer is null
                ? Task.FromResult(Questions.Single(t => t.Name == name).Text)
                : Task.Run(async () =>
                {
                    var heard = await recognizer.TranscribeAsync(samples, default);
                    textAt = clock.Elapsed.TotalMilliseconds;
                    return heard;
                });
            var frame = capture.CaptureWithout(stage.Overlay, monitor);
            if (!IsOurPicture(frame, expected))
            {
                Console.WriteLine("STOPPED: something else is on the screen. Nothing was sent.");
                return 1;
            }

            var image = new AiImage(frame.ToPng(map.ImageWidth, map.ImageHeight), map.ImageWidth, map.ImageHeight);
            var pictureAt = clock.Elapsed.TotalMilliseconds;
            var question = await hearing;
            Console.WriteLine();
            Console.WriteLine($"[{name}] {question}");

            double? firstText = null, firstCommand = null;
            var parser = new ScriptParser();
            var answer = Guid.NewGuid();
            var commands = new List<ScriptCommand>();
            void Take(IReadOnlyList<ScriptCommand> arrived)
            {
                foreach (var command in arrived)
                {
                    firstCommand ??= clock.Elapsed.TotalMilliseconds;
                    commands.Add(command);
                    if (map.ToScreen(command) is { } placed)
                    {
                        stage.Add(answer, placed);
                    }
                }
            }

            stage.StartTiming(clock);
            await foreach (var piece in conversation.SendAsync(new(question, image), default))
            {
                firstText ??= clock.Elapsed.TotalMilliseconds;
                Take(parser.Feed(piece));
            }

            Take(parser.Complete());
            var allAt = clock.Elapsed.TotalMilliseconds;
            stage.WaitUntilDrawn();

            foreach (var command in commands)
            {
                Console.WriteLine($"    {Describe(command)}");
                if (command is Circle { } circle && (circle.Label ?? circle.Target) is { } label && PlantCell.Named(label) is { } part)
                {
                    var ok = PlantCell.Marks(part, InPicture(circle, map));
                    circles++;
                    right += ok ? 1 : 0;
                    Console.WriteLine($"      {(ok ? "covers" : "MISSES")} the {part.Names[0]}");
                }
            }

            foreach (var skipped in parser.Skipped)
            {
                Console.WriteLine($"    skipped: {skipped.Text} ({skipped.Reason})");
            }

            var timing = new Timing(name, textAt, pictureAt, firstText, firstCommand, stage.FirstStroke);
            timings.Add(timing);
            Console.WriteLine($"    ms since release: text {textAt:F0}, picture {pictureAt:F0}, first AI text {firstText:F0}, first line {firstCommand:F0}, first stroke {stage.FirstStroke:F0}, all received {allAt:F0}");
            stage.SaveCopy(Path.Combine(Tools, "scratch", $"ask-{model}-{name}.png"));
            Thread.Sleep(800);
        }

        Console.WriteLine();
        var report = new Report();
        var quick = timings.Count(t => t.FirstCommand <= 2500);
        report.Check("first line", quick >= Math.Ceiling(timings.Count * 0.8), $"{quick} of {timings.Count} within 2500 ms: {string.Join(", ", timings.Select(t => $"{t.FirstCommand:F0}"))}");
        report.Check("circles", circles > 0 && right >= circles * 0.9, $"{right} of {circles} cover the right part");
        return report.ExitCode;
    }

    /// <summary>The rules for screen commands from docs/script-format.md.</summary>
    public static string Instructions(PixelMap map) => $$"""
        You are a friendly teacher beside a student. You see a picture of their screen, {{map.ImageWidth}}x{{map.ImageHeight}} pixels,
        and answer by speaking and by drawing on it.
        Answer only with JSON objects, one per line, and nothing else around them. No code fences.
        Coordinates are pixels of the picture, from its top left corner.
        {"say":"..."} speaks one short sentence.
        {"circle":[cx,cy,rx,ry],"label":"..."} circles something. rx and ry are half its width and half its height.
        {"box":[x,y,w,h],"label":"..."} outlines a box. {"highlight":[x,y,w,h]} fills one lightly.
        {"underline":[x1,y1,x2,y2]} underlines.
        {"arrow":[[x,y],[x,y]],"label":"..."} points from the first point to the last. {"line":[[x,y],[x,y]]} is a line.
        {"text":"...","at":[x,y]} writes by hand. {"label":"...","at":[x,y],"to":[x,y]} names something from a free place beside it.
        Start with one short say line, then draw at once. Then go on in turns: say, draw. Use at most 8 lines in all.
        Circle things exactly at their edges, and label each circle with the name of the part.
        Speak and write in the language of the question. If it mixes Hindi and English, mix them the same way.
        """;

    /// <summary>
    /// The stored test picture, or null when its parts are no longer where <see cref="PlantCell"/> says. Circles
    /// would then be judged against the wrong places.
    /// </summary>
    public static CapturedFrame? TestPictureFile()
    {
        var now = Path.Combine(Tools, "scratch", "plant-cell-now.png");
        Directory.CreateDirectory(Path.GetDirectoryName(now)!);
        PictureFile.Save(now, PlantCell.Width, PlantCell.Height, PlantCell.Draw);
        var stored = PictureFile.Load(PlantCell.File);
        if (IsOurPicture(stored, PictureFile.Load(now)))
        {
            return stored;
        }

        Console.WriteLine("STOPPED: assets/plant-cell.png is out of date. Run make-picture and build again.");
        return null;
    }

    /// <summary>
    /// The owner's own screen must never reach an AI in this proof. Unless the whole screen shows our test
    /// picture, nothing is sent.
    /// </summary>
    private static bool IsOurPicture(CapturedFrame frame, CapturedFrame expected)
    {
        if (frame.Width != expected.Width || frame.Height != expected.Height)
        {
            return false;
        }

        for (var y = 0; y < frame.Height; y++)
        {
            for (var x = 0; x < frame.Width; x++)
            {
                var (a, b) = ((y * frame.Stride) + (x * 4), (y * expected.Stride) + (x * 4));
                for (var c = 0; c < 3; c++)
                {
                    if (Math.Abs(frame.Bgra[a + c] - expected.Bgra[b + c]) > 12)
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    /// <summary>The circle in pixels of the 1920x1200 test picture.</summary>
    public static RectD InPicture(Circle c, PixelMap map)
    {
        var (x, y) = ((double)PlantCell.Width / map.ImageWidth, (double)PlantCell.Height / map.ImageHeight);
        return new((c.Center.X - c.Rx) * x, (c.Center.Y - c.Ry) * y, c.Rx * 2 * x, c.Ry * 2 * y);
    }

    private static string Describe(ScriptCommand command) => command switch
    {
        Say s => $"say: {s.Text}",
        Circle c => $"circle {c.Label} at {c.Center.X:F0},{c.Center.Y:F0} size {c.Rx:F0},{c.Ry:F0}",
        Polyline p => $"{p.Kind} {p.Label}",
        _ => command.ToString(),
    };

    /// <summary>The overlay with the drawings of the current answer, drawn on its own thread as they arrive.</summary>
    private sealed class Stage : IDisposable
    {
        private readonly MonitorInfo _monitor;
        private readonly Scene _scene = new();
        private readonly ConcurrentDictionary<Guid, TimeSpan> _starts = new();
        private readonly Stopwatch _time = Stopwatch.StartNew();
        private readonly Thread _drawing;
        private readonly ClearButton _button;
        private readonly object _gate = new();
        private Stopwatch? _sinceRelease;
        private TimeSpan _busyUntil;
        private bool _stop;

        public Stage(MonitorInfo monitor)
        {
            _monitor = monitor;
            Overlay = new OverlayWindow(monitor);
            Overlay.Render(_ => { });
            Overlay.Show();
            _button = new ClearButton(monitor);
            _button.Clicked += RemoveAll;
            _scene.Changed += () => (_scene.Items.Count > 0 ? (Action)_button.Show : _button.Hide)();
            _drawing = new Thread(DrawAll) { IsBackground = true };
            _drawing.Start();
        }

        public OverlayWindow Overlay { get; }

        public double? FirstStroke { get; private set; }

        public void StartTiming(Stopwatch sinceRelease)
        {
            lock (_gate)
            {
                (_sinceRelease, FirstStroke) = (sinceRelease, null);
            }
        }

        public void Add(Guid answer, ScriptCommand command)
        {
            lock (_gate)
            {
                _scene.Add(answer, command, null);
            }
        }

        public void Clear()
        {
            RemoveAll();
            Thread.Sleep(100);
        }

        public void WaitUntilDrawn()
        {
            Thread.Sleep(50);
            while (_time.Elapsed < _busyUntil)
            {
                Thread.Sleep(20);
            }
        }

        /// <summary>The finished answer over the test picture, made without looking at the screen.</summary>
        public void SaveCopy(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            PictureFile.Save(path, (int)_monitor.Bounds.Width, (int)_monitor.Bounds.Height, context =>
            {
                PlantCell.Draw(context);
                using var ink = new InkRenderer(context);
                context.Transform = Matrix3x2.CreateTranslation((float)-_monitor.Bounds.X, (float)-_monitor.Bounds.Y);
                foreach (var item in _scene.Items)
                {
                    ink.Draw(item, TimeSpan.FromHours(1), 1);
                }
            });
        }

        public void Dispose()
        {
            _button.Dispose();
            _stop = true;
            _drawing.Join();
            Overlay.Dispose();
        }

        private void RemoveAll()
        {
            lock (_gate)
            {
                _scene.Clear();
                _busyUntil = default; // the next drawing need not wait for ones that are gone
            }
        }

        private void DrawAll()
        {
            InkRenderer? ink = null;
            ID2D1DeviceContext? madeFor = null;
            while (!_stop)
            {
                IReadOnlyList<SceneItem> items;
                lock (_gate)
                {
                    items = _scene.Items;
                }

                var strokeShown = false;
                Overlay.Render(context =>
                {
                    if (madeFor != context)
                    {
                        ink?.Dispose();
                        (ink, madeFor) = (new InkRenderer(context), context);
                    }

                    context.Transform = Matrix3x2.CreateTranslation((float)-_monitor.Bounds.X, (float)-_monitor.Bounds.Y);
                    var now = _time.Elapsed;
                    foreach (var item in items)
                    {
                        if (!_starts.TryGetValue(item.Id, out var start))
                        {
                            // Each drawing waits for the one before it.
                            start = now > _busyUntil ? now : _busyUntil;
                            _starts[item.Id] = start;
                            _busyUntil = start + ink!.Duration(item);
                        }

                        if (now > start)
                        {
                            ink!.Draw(item, now - start, 1);
                            strokeShown |= item.Command is not Say;
                        }
                    }

                    context.Transform = Matrix3x2.Identity;
                });

                lock (_gate)
                {
                    if (strokeShown && FirstStroke is null && _sinceRelease is not null)
                    {
                        FirstStroke = _sinceRelease.Elapsed.TotalMilliseconds;
                    }
                }
            }

            ink?.Dispose();
        }
    }
}
