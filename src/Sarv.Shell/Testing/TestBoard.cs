using System.Diagnostics;
using System.Globalization;
using Microsoft.UI.Xaml;
using Sarv.Board;
using Sarv.Board.Pictures;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Core.Seeing;
using Sarv.Core.Settings;
using Sarv.Core.Tracking;
using Sarv.Fakes;
using Sarv.Shell.Logic;
using Sarv.Windows;
using Windows.System;

namespace Sarv.Shell.Testing;

/// <summary>The blackboard for the proof app, which cannot show WinUI itself. It obeys lines as <see cref="TestIsland"/> does.</summary>
internal sealed class TestBoard
{
    // Keeps the program alive while the board is closed.
    private readonly Window _keep = new() { Title = "Sarv test" };
    private readonly FakeSettings _settings = new();
    private readonly BoardStage _stage;
    private readonly PicturesOnOrder _pictures = new();
    private readonly List<double> _gaps = [];
    private readonly bool _isApart;
    private readonly string? _folder;
    private readonly BoardKeeper? _keeper;
    private Apart? _apart;
    private volatile Exported? _exported;
    private Guid _answer = Guid.NewGuid();
    private Task _going = Task.CompletedTask;
    private CancellationTokenSource _writing = new();
    private long _last;
    private int _painted;

    /// <param name="isApart">Whether the board is to open where nobody can see it.</param>
    /// <param name="folder">For its boards. Null when none are to be kept.</param>
    public TestBoard(bool isApart, string? folder)
    {
        (_isApart, _folder) = (isApart, folder);
        var folders = folder is null ? null : new SarvFolders(Path.Combine(folder, "private"), Path.Combine(folder, "saved"));
        _keeper = folders is null ? null : KeptBoards.In(folders, _settings);
        _stage = new(_keep.DispatcherQueue, _settings, TimeProvider.System)
        {
            Words = KeptBoards.Words,
            Keeper = _keeper,
            Exports = folders is null ? null : KeptBoards.ExportsTo(folders),
            AsksForFront = !isApart,
            PictureFinder = _pictures,
        };
        _stage.Exported += exported => _exported = exported;
        _stage.Painted += () =>
        {
            var now = Stopwatch.GetTimestamp();
            lock (_gaps)
            {
                _gaps.Add(Stopwatch.GetElapsedTime(_last, now).TotalMilliseconds);
            }

            _last = now;
            Interlocked.Increment(ref _painted);
        };
        Orders.Obey(_keep.DispatcherQueue, Obey);
        Console.WriteLine("ready");
    }

    private static ScriptCommand Read(string line) => new ScriptParser().Feed(line + "\n").Single();

    /// <summary>A screen of ours, from a file.</summary>
    private static ScreenPicture Seen(MonitorInfo monitor, string png) => new(
        new([], 1, 1), new(monitor.Bounds, 1, 1), monitor, new GrayFrame(new byte[1], 1, 1), [], File.ReadAllBytesAsync(png));

    private string Obey(string line)
    {
        var (order, rest) = line.IndexOf(' ') is > 0 and var space ? (line[..space], line[(space + 1)..]) : (line, "");
        switch (order)
        {
            case "get-ready":
                _going = _stage.GetReadyAsync();
                break;
            case "open":
                var monitor = Place();
                _going = _stage.OpenAsync(monitor, rest.Length > 0 ? Seen(monitor, rest) : null, default);
                break;
            case "open-list":
                _going = _stage.OpenListAsync(Place(), default);
                break;
            case "hide-list":
                _stage.HideList();
                break;
            case "choose":
                // By its title, as a click on it does.
                _going = _stage.ChooseAsync(_keeper!.List().First(b => b.Title == rest));
                break;
            case "new":
                _stage.StartNew();
                break;
            case "exported":
                // What the last export said, and its first file. Each is told once.
                var exported = _exported;
                _exported = null;
                return exported is null ? "" : $"{exported.Message}|{exported.Path}";
            case "export":
                _stage.Export(Enum.Parse<ExportKind>(rest));
                break;
            case "pin":
                // A block, as the student would move it.
                var to = rest.Split(' ');
                _stage.Current.Pin(to[0], new(double.Parse(to[1], CultureInfo.InvariantCulture), double.Parse(to[2], CultureInfo.InvariantCulture)));
                break;
            case "list-costs":
                return Cost(() => _keeper!.List(51));
            case "write-costs":
                return WriteCosts();
            case "write":
                _going = WriteAfter(_going, Read(rest));
                break;
            case "ask":
                // The view follows a new answer again.
                _answer = Guid.NewGuid();
                break;
            case "finish":
                _writing.Cancel();
                _writing = new();
                break;
            case "going":
                if (_going.IsFaulted)
                {
                    throw _going.Exception!;
                }

                return _going.IsCompleted ? "no" : "yes";
            case "add":
                _stage.Current.Add(_answer, rest.Contains("Why", StringComparison.Ordinal) ? Writer.Student : Writer.Teacher, Read(rest));
                break;
            case "draw":
                // As the student's pen will: on the first block, and beside all of them.
                var wave = Enumerable.Range(0, 40).Select(i => new Pt(i * 6, 46 + (5 * Math.Sin(i / 3.0)))).ToList();
                _stage.Current.AddStroke(new(wave, "#FFB3C7", 3), _stage.Current.State.Blocks[0].Id);
                _stage.Current.AddStroke(new([.. wave.Select(p => new Pt(p.X + 640, p.Y - 16))], "#FFB3C7", 5), null);
                break;
            case "hand":
                Hand(rest.Split(' '));
                break;
            case "key":
                _stage.Tools.Key(Enum.Parse<VirtualKey>(rest));
                _stage.Tools.KeyUp(Enum.Parse<VirtualKey>(rest));
                break;
            case "tool":
                return $"{_stage.Tools.Tool}";
            case "typed":
                // An answer is one line.
                return $"{_stage.Tools.Text?.Typed.ReplaceLineEndings(" / ")}";
            case "strokes":
                return $"{_stage.Current.State.Blocks.Sum(b => b.Strokes.Count)}";
            case "where":
                // The first is 0.
                var area = _stage.View.Blocks[int.Parse(rest, CultureInfo.InvariantCulture)].Area;
                return string.Create(CultureInfo.InvariantCulture, $"{area.X} {area.Y} {area.Width} {area.Height}");
            case "undo":
                _stage.Tools.Undo();
                break;
            case "hand-costs":
                return HandCosts();
            case "hand-goes":
                _going = HandGoes(rest == "drag");
                break;
            case "keep":
                _stage.KeepScreen();
                break;
            case "found":
                // A picture from a file, or nothing, for the block that has waited longest.
                _pictures.End(rest.Length > 0 ? new(File.ReadAllBytes(rest), 0, 0, "Sarv, CC0 1.0, a picture of ours", null) : null);
                break;
            case "light":
                _settings.Save(_settings.Current with { LightBoard = rest == "on" });
                break;
            case "lose":
                _stage.LoseGraphics();
                break;
            case "down":
                _stage.View.Pan(0, -double.Parse(rest, CultureInfo.InvariantCulture));
                break;
            case "page":
                // The first is 1.
                var top = _stage.View.ToWindow(new(0, (int.Parse(rest, CultureInfo.InvariantCulture) - 1) * _stage.Current.State.Page.Height));
                _stage.View.Pan(0, -top.Y);
                break;
            case "zoom":
                _stage.View.Zoom(double.Parse(rest, CultureInfo.InvariantCulture), default);
                break;
            case "painted":
                return $"{Volatile.Read(ref _painted)}";
            case "frames":
                // The first gap reaches back to before the last answer.
                lock (_gaps)
                {
                    var gaps = string.Join(' ', _gaps.Skip(1).Select(g => g.ToString("F2", CultureInfo.InvariantCulture)));
                    _gaps.Clear();
                    return gaps;
                }

            case "escape-costs":
                // Every program waits for its keys while this is asked.
                var costs = Enumerable.Range(0, 200).Select(i =>
                {
                    var from = Stopwatch.GetTimestamp();
                    _ = _stage.OwnsEscape;
                    return Stopwatch.GetElapsedTime(from).TotalMilliseconds;
                }).Order().ToList();
                return string.Create(CultureInfo.InvariantCulture, $"{costs[100]:F3} {costs[^1]:F3}");
            case "title":
                return _stage.Sight.Title;
            case "blocks":
                return $"{_stage.Sight.Blocks.Count}";
            case "close":
                _stage.Close();
                break;
            case "tidy":
                // What nobody uses any more goes back to Windows now, and not when .NET likes.
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                break;
            case "keep-graphics":
                // For so many seconds after it is closed, instead of two minutes.
                _stage.KeepsGraphics = TimeSpan.FromSeconds(double.Parse(rest, CultureInfo.InvariantCulture));
                break;
            default:
                return $"unknown: {line}";
        }

        return "done";
    }

    /// <summary>What the pointer does, in places on the board. Nothing of the real one is touched.</summary>
    private void Hand(string[] words)
    {
        switch (words)
        {
            case ["pen"]:
                _stage.Tools.Tool = BoardTool.Pen;
                return;
            case ["select"]:
                _stage.Tools.Tool = BoardTool.Select;
                return;
            case ["keep"]:
                _stage.Tools.KeepText();
                return;
            case ["leave"]:
                _stage.Tools.LeaveText();
                return;
        }

        var numbers = words.Skip(1).Select(w => double.Parse(w, CultureInfo.InvariantCulture)).ToList();
        var at = _stage.View.ToWindow(new(numbers[0], numbers[1]));
        var (kind, pressure) = numbers.Count > 2 ? (PointerKind.Pen, numbers[2]) : (PointerKind.Mouse, (double?)null);
        switch (words[0])
        {
            case "down":
                _stage.Tools.Down(at, kind, 0, pressure);
                break;
            case "move":
                _stage.Tools.Move(at, kind, 0, pressure);
                break;
            case "up":
                _stage.Tools.Up(at);
                break;
            case "double":
                _stage.Tools.DoubleClick(at);
                break;
        }
    }

    /// <summary>A quick hand for three seconds: it draws, or drags the third block.</summary>
    private async Task HandGoes(bool drags)
    {
        var (tools, from) = (_stage.Tools, _stage.View.Blocks[2].Area);
        tools.Tool = drags ? BoardTool.Select : BoardTool.Pen;
        Pt At(double seconds)
        {
            var (x, y) = (Math.Cos(seconds * 5) * 200, Math.Sin(seconds * 7) * 150);
            return _stage.View.ToWindow(drags ? new(from.X + 210 + x, from.Y + 10 + y) : new(700 + (x * 2), 450 + (y * 2)));
        }

        var clock = Stopwatch.StartNew();
        tools.Down(At(0));
        for (var at = 0.0; at < 3; at = clock.Elapsed.TotalSeconds)
        {
            tools.Move(At(at));
            await Task.Delay(1);
        }

        tools.Up(At(3));
        tools.Tool = BoardTool.Select;
    }

    /// <summary>
    /// How long it takes until a movement of the hand is drawn, in ms: the middle one and the longest of the first and of
    /// the last hundred of a long stroke, its end, a block that is dragged, and its end.
    /// </summary>
    private string HandCosts()
    {
        using var painted = new AutoResetEvent(false);
        void Paint() => painted.Set();
        _stage.Painted += Paint;
        try
        {
            var tools = _stage.Tools;
            tools.Tool = BoardTool.Pen;
            List<double> drawing = [], dragging = [];
            Time(() => tools.Down(Around(0), PointerKind.Pen, 0, 0.5));
            for (var i = 1; i < 4000; i++)
            {
                // Most are fed as a quick hand does. Only those that count wait until all before them is drawn.
                var (at, pressure) = (Around(i), 0.5 + (0.3 * Math.Sin(i / 40.0)));
                if (i is < 100 or >= 3900)
                {
                    drawing.Add(Time(() => tools.Move(at, PointerKind.Pen, 0, pressure)));
                }
                else
                {
                    tools.Move(at, PointerKind.Pen, 0, pressure);
                    if (i % 4 == 0)
                    {
                        painted.WaitOne(50);
                    }
                }
            }

            var penUp = Time(() => tools.Up(Around(4000)));
            tools.Tool = BoardTool.Select;
            var block = _stage.View.Blocks[2].Area;
            var from = _stage.View.ToWindow(new(block.X + 10, block.Y + 10));
            Time(() => tools.Down(from));
            for (var i = 1; i < 100; i++)
            {
                dragging.Add(Time(() => tools.Move(new(from.X + (i * 5), from.Y + (i * 3)))));
            }

            var drop = Time(() => tools.Up(new(from.X + 500, from.Y + 300)));
            return string.Create(CultureInfo.InvariantCulture,
                $"{Middle(drawing[..99]):F1} {drawing[..99].Max():F1} {Middle(drawing[99..]):F1} {drawing[99..].Max():F1} {penUp:F1} {Middle(dragging):F1} {dragging.Max():F1} {drop:F1}");
        }
        finally
        {
            _stage.Painted -= Paint;
        }

        static double Middle(IEnumerable<double> of) => of.Order().ElementAt(of.Count() / 2);

        static Pt Around(int i) => new(760 + ((100 + (i * 0.07)) * Math.Cos(i / 60.0)), 470 + ((100 + (i * 0.07)) * Math.Sin(i / 60.0)));

        double Time(Action move)
        {
            while (painted.WaitOne(30))
            {
            }

            var from = Stopwatch.GetTimestamp();
            move();
            return painted.WaitOne(1000) ? Stopwatch.GetElapsedTime(from).TotalMilliseconds : 1000;
        }
    }

    private MonitorInfo Place()
    {
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        if (_isApart)
        {
            monitor = Apart.Beside(monitor);
            _apart ??= new(Texts.Get(Text.BoardTitle), monitor);
        }

        return monitor;
    }

    /// <summary>The middle one of nine times and the longest, in ms.</summary>
    private static string Cost(Action action)
    {
        var costs = Enumerable.Range(0, 9).Select(_ =>
        {
            var from = Stopwatch.GetTimestamp();
            action();
            return Stopwatch.GetElapsedTime(from).TotalMilliseconds;
        }).Order().ToList();
        return string.Create(CultureInfo.InvariantCulture, $"{costs[4]:F0} {costs[^1]:F0}");
    }

    /// <summary>The blocks of now and five pictures of 3 MB, which is a large screen. They go to a folder of their own.</summary>
    private string WriteCosts()
    {
        var folder = Path.Combine(_folder!, "costs");
        var keeper = new BoardKeeper(folder, TimeProvider.System) { Words = KeptBoards.Words };
        var blocks = _stage.Current.State.Blocks.Where(b => b.Content is not Picture).Take(55).ToList();
        for (var i = 0; i < 5; i++)
        {
            var png = new byte[3_000_000];
            new Random(i).NextBytes(png);
            blocks.Add(new($"b{1000 + i}", default, Writer.Student, new Picture("x", "x")) { Picture = new(png, 2560, 1600, "", null) });
        }

        var board = new Blackboard(_stage.Current.State with { Id = Guid.NewGuid(), Blocks = blocks });
        var costs = Cost(() =>
        {
            board.AddTalk(new(true, "Another change"));
            keeper.Keep(board.State);
            keeper.FlushAsync().Wait();
        });
        var size = new FileInfo(keeper.PathOf(board.State.Id)!).Length / 1e6;
        Directory.Delete(folder, recursive: true);
        return string.Create(CultureInfo.InvariantCulture, $"{costs} {blocks.Count} {size:F1}");
    }

    private async Task WriteAfter(Task before, ScriptCommand command)
    {
        await before;
        await _stage.WriteAsync(_answer, command, _writing.Token);
    }

    /// <summary>Nobody is asked: what is found is what the proof says, when it says so.</summary>
    private sealed class PicturesOnOrder : IPictureFinder
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<TaskCompletionSource<PictureData?>> _waiting = new();

        public Task<PictureData?> FindAsync(string search, string caption, CancellationToken ct)
        {
            var waiting = new TaskCompletionSource<PictureData?>(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiting.Enqueue(waiting);
            return waiting.Task;
        }

        public void End(PictureData? found)
        {
            if (!_waiting.TryDequeue(out var waiting))
            {
                throw new InvalidOperationException("No picture is looked for.");
            }

            waiting.SetResult(found);
        }
    }
}
