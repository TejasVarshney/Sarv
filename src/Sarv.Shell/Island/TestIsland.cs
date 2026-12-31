using System.Diagnostics;
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Sarv.Shell.Logic;
using Windows.UI.ViewManagement;

namespace Sarv.Shell.Island;

/// <summary>
/// The island for the proof app, which cannot show WinUI itself: it obeys lines on standard input, answers each with
/// one line, and ends when its input ends. Nothing here is used by students.
/// </summary>
internal sealed class TestIsland
{
    private readonly IslandWindow _window;
    private readonly LevelMeter _meter = new();
    private readonly TextBlock _text = new() { Style = (Style)Application.Current.Resources["IslandTextStyle"], HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Border _content = new() { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly List<double> _gaps = [];
    private long _last;
    private IslandFace? _face;

    public TestIsland(IslandWindow window)
    {
        _window = window;
        _content.Child = _text;
        _window.Show(_content, () => new(44, 12, IslandPlace.FromTop), isMoving: false);
        Size(44, 12);
        var frames = 0;
        CompositionTarget.Rendering += (_, _) =>
        {
            if (++frames == 5)
            {
                Graphics.LetTheDriverChooseAgain();
            }

            var now = Stopwatch.GetTimestamp();
            _gaps.Add(Stopwatch.GetElapsedTime(_last, now).TotalMilliseconds);
            _last = now;
        };
        _window.Appear();
        Console.WriteLine(_window.Handle);
        new Thread(() =>
        {
            using var orders = new StreamReader(Console.OpenStandardInput(), System.Text.Encoding.UTF8);
            while (orders.ReadLine() is { } line)
            {
                _window.DispatcherQueue.TryEnqueue(() => Console.WriteLine(Obey(line)));
            }

            _window.DispatcherQueue.TryEnqueue(Application.Current.Exit);
        }) { IsBackground = true }.Start();
    }

    private static double Number(string word) => double.Parse(word, CultureInfo.InvariantCulture);

    private void Size(double width, double height)
    {
        (_content.Width, _content.Height, _content.Margin) = (width, height, new(0, IslandPlace.FromTop, 0, 0));
        _window.ChangeTo(new(width, height, IslandPlace.FromTop), atOnce: false);
    }

    private void Show(string name, bool isMoving)
    {
        _meter.Hear(0.7f);
        _meter.Step(TimeSpan.FromSeconds(1));
        _face = new(Samples.All[name], new(Colours.Parse(new Sarv.Core.Settings.SarvSettings().PenColour), _meter, _window.Widest, isMoving));
        _face.Resized += () => _window.ChangeTo(_face.Pill, atOnce: true);
        _window.Show(_face, () =>
        {
            _face.Fit();
            return _face.Pill;
        }, isMoving);
    }

    private string Obey(string line)
    {
        var words = line.Split(' ');
        switch (words[0])
        {
            case "size":
                Size(Number(words[1]), Number(words[2]));
                break;
            case "text":
                _text.Text = line[5..];
                break;
            case "state" when words[1] == "block":
                (_content.Child, _content.Background) = (null, new SolidColorBrush(Microsoft.UI.Colors.Magenta));
                (_content.Width, _content.Height, _content.Margin) = (580, 300, default);
                break;
            case "state":
                (_content.Child, _content.Background) = (_text, null);
                break;
            case "samples":
                return string.Join(' ', Samples.All.Keys);
            case "sample":
                Show(words[1], isMoving: false);
                break;
            case "move-to":
                Show(words[1], isMoving: new UISettings().AnimationsEnabled);
                break;
            case "scale":
                _window.MoveTo(_window.Monitor with { Scale = Number(words[1]) });
                break;
            case "open":
                Show("open", isMoving: false);
                _window.TakeKeyboard();
                _face!.UpdateLayout();
                _face.TextBox.Focus(FocusState.Programmatic);
                break;
            case "typing":
                return _face?.TextBox.FocusState is null or FocusState.Unfocused ? "no" : "yes";
            case "close":
                _window.GiveKeyboardBack();
                _window.Show(_content, () => new(44, 12, IslandPlace.FromTop), isMoving: false);
                break;
            case "where":
                var p = _window.PillOnScreen;
                return string.Join(' ', new[] { p.X, p.Y, p.Width, p.Height, _window.Pill.Corner * _window.Scale }.Select(n => n.ToString(CultureInfo.InvariantCulture)));
            case "ticks":
                // The first gap reaches back to before the last answer.
                var gaps = string.Join(' ', _gaps.Skip(1).Select(g => g.ToString("F2", CultureInfo.InvariantCulture)));
                _gaps.Clear();
                return gaps;
            case "card":
                return Environment.GetEnvironmentVariable(GraphicsChoice.Variable) ?? "none";
            default:
                return $"unknown: {line}";
        }

        return "done";
    }
}
