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
    private Apart? _apart;
    private Guid _answer = Guid.NewGuid();
    private Task _going = Task.CompletedTask;
    private CancellationTokenSource _writing = new();
    private long _last;
    private int _painted;

    /// <param name="isApart">Whether the board is to open where nobody can see it.</param>
    public TestBoard(bool isApart)
    {
        _isApart = isApart;
        _stage = new(_keep.DispatcherQueue, _settings, TimeProvider.System)
        {
            Words = new(Texts.Get(Text.BoardTitle), Texts.Get(Text.BoardClose), Texts.Get(Text.BoardScreen)),
            AsksForFront = !isApart,
            PictureFinder = _pictures,
        };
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
                var monitor = Monitors.All().Single(m => m.IsPrimary);
                if (_isApart)
                {
                    monitor = Apart.Beside(monitor);
                    _apart ??= new(Texts.Get(Text.BoardTitle), monitor);
                }

                _going = _stage.OpenAsync(monitor, rest.Length > 0 ? Seen(monitor, rest) : null, default);
                break;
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
            case "blocks":
                return $"{_stage.Sight.Blocks.Count}";
            case "close":
                _stage.Close();
                break;
            default:
                return $"unknown: {line}";
        }

        return "done";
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
