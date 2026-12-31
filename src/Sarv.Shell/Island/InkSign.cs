using System.Diagnostics;
using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Island;

internal enum SignKind
{
    Dot,

    /// <summary>Follows the student's voice.</summary>
    Voice,

    /// <summary>Three dots that swell one after another.</summary>
    Thinking,

    /// <summary>Sarv is speaking. How loud is not known, so it moves at a calm pace of its own.</summary>
    Speaking,
}

/// <summary>A few strokes of the student's pen, which say what Sarv is doing. It costs nothing while it is a dot.</summary>
internal sealed partial class InkSign : Grid
{
    private const float Thick = 3;
    private const float Tall = 20;

    /// <summary>The middle of a voice is louder than its ends.</summary>
    private static readonly double[] Weights = [0.45, 0.8, 1, 0.7, 0.4];

    private readonly SignKind _kind;
    private readonly LevelMeter? _meter;
    private readonly bool _isMoving;
    private readonly (SpriteVisual Bar, RectangleClip Clip)[] _bars;
    private readonly long _start = Stopwatch.GetTimestamp();
    private long _last = Stopwatch.GetTimestamp();

    /// <param name="meter">Only for <see cref="SignKind.Voice"/>.</param>
    /// <param name="isMoving">Whether the student wants movement. The voice is shown anyway: it tells that Sarv hears.</param>
    public InkSign(SignKind kind, global::Windows.UI.Color ink, LevelMeter? meter, bool isMoving)
    {
        (_kind, _meter, _isMoving) = (kind, meter, isMoving);
        var count = kind switch { SignKind.Dot => 1, SignKind.Thinking => 3, _ => Weights.Length };
        Width = (count * Thick) + ((count - 1) * Thick);
        Height = kind == SignKind.Dot ? Thick + 1 : Tall;
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Center;

        var compositor = ElementCompositionPreview.GetElementVisual(this).Compositor;
        var all = compositor.CreateContainerVisual();
        var brush = compositor.CreateColorBrush(ink);
        _bars = new (SpriteVisual, RectangleClip)[count];
        for (var i = 0; i < count; i++)
        {
            var bar = compositor.CreateSpriteVisual();
            bar.Brush = brush;
            var clip = compositor.CreateRectangleClip();
            bar.Clip = clip;
            all.Children.InsertAtTop(bar);
            _bars[i] = (bar, clip);
        }

        ElementCompositionPreview.SetElementChildVisual(this, all);
        Draw(0);
        if (kind == SignKind.Voice || (isMoving && kind != SignKind.Dot))
        {
            Loaded += (_, _) => CompositionTarget.Rendering += OnFrame;
            Unloaded += (_, _) => CompositionTarget.Rendering -= OnFrame;
        }
    }

    private void OnFrame(object? sender, object e)
    {
        var now = Stopwatch.GetTimestamp();
        _meter?.Step(Stopwatch.GetElapsedTime(_last, now));
        _last = now;
        Draw(Stopwatch.GetElapsedTime(_start, now).TotalSeconds);
    }

    private void Draw(double seconds)
    {
        for (var i = 0; i < _bars.Length; i++)
        {
            var share = _kind switch
            {
                SignKind.Voice => (_meter?.Level ?? 0) * Weights[i],
                SignKind.Thinking when _isMoving => 0.35 * Math.Pow(Math.Max(0, Math.Sin((seconds * 5) - (i * 0.9))), 2),
                SignKind.Speaking when _isMoving => Weights[i] * (0.35 + (0.3 * Math.Sin((seconds * 6) + (i * 1.7)))),
                SignKind.Speaking => Weights[i] * 0.5,
                _ => 0,
            };
            var thick = _kind == SignKind.Dot ? Thick + 1 : Thick;
            var tall = (float)(thick + ((Tall - thick) * share));
            var (bar, clip) = _bars[i];
            bar.Size = new(thick, tall);
            bar.Offset = new(i * 2 * Thick, ((float)Height - tall) / 2, 0);
            (clip.Left, clip.Top, clip.Right, clip.Bottom) = (0, 0, thick, tall);
            var round = new Vector2(thick / 2);
            (clip.TopLeftRadius, clip.TopRightRadius, clip.BottomLeftRadius, clip.BottomRightRadius) = (round, round, round, round);
        }
    }
}
