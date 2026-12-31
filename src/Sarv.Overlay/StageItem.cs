using System.Numerics;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Seeing;
using Sarv.Ink;

namespace Sarv.Overlay;

/// <summary>One drawing on the stage. The stage's lock guards everything that changes.</summary>
internal sealed class StageItem(Guid answer, ScriptCommand command, ScreenPicture picture, InkStyle style, TimeSpan asked)
{
    private static readonly Placement InPicture = new(1, default, DrawnState.Visible);

    public SceneItem Scene { get; private set; } = new(Guid.NewGuid(), answer, command, null);

    public ScreenPicture Picture { get; } = picture;

    public InkStyle Style { get; } = style;

    public TimeSpan Asked { get; } = asked;

    /// <summary>Ends when the pen has finished.</summary>
    public TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Null until the drawing thread has prepared it.</summary>
    public PreparedInk? Ink { get; private set; }

    public Home Home { get; private set; } = null!;

    /// <summary>What it marks, in screen pixels of the picture.</summary>
    public RectD Spot { get; private set; }

    public Vector2 LabelAt { get; private set; }

    /// <summary>What all of its ink covers, in screen pixels of the picture. Known once it has started.</summary>
    public RectD InkBounds { get; private set; }

    /// <inheritdoc cref="PreparedInk.Pieces"/>
    public IReadOnlyList<RectD> Pieces { get; private set; } = [];

    /// <summary>Set for a highlight.</summary>
    public Tint? Tint { get; private set; }

    public Placement Place { get; private set; } = InPicture;

    public Fade Fade { get; private set; } = Fade.At(1);

    public TimeSpan? Started { get; private set; }

    /// <summary>Shown whole from now on, however far the pen has got.</summary>
    public bool IsCompleted { get; set; }

    public DrawnItem Drawn => new(Scene.AnswerId, Place.Map(Scene.Command), Scene.Command, Place.State, Picture);

    public static PreparedInk Prepare(SceneItem scene, InkStyle style) => new(scene.Command, scene.Id.GetHashCode(), style);

    public void Prepared(PreparedInk ink)
    {
        Ink = ink;
        (Spot, var at) = SpotOf(Scene.Command, ink, Picture.Monitor.Bounds);
        Home = StageLogic.HomeOf(Picture, at);
    }

    /// <summary>Whether it is somewhere else now, or in another state.</summary>
    public bool Move(Placement to, TimeSpan now)
    {
        if (to == Place)
        {
            return false;
        }

        Place = to;
        Fade = Started is null ? Fade.At(StageLogic.Opacity(to.State)) : Fade.To(to.State, now);
        return true;
    }

    /// <param name="monitor">The monitor it is on now.</param>
    /// <param name="taken">What other drawings cover now, in screen pixels.</param>
    public void Start(TimeSpan now, RectD monitor, IReadOnlyList<RectD> taken)
    {
        Started = now;
        if (Ink!.LabelSize != default)
        {
            PlaceLabel(monitor, taken);
        }

        Pieces = [.. Ink.Pieces(new(LabelAt.X, LabelAt.Y))];
        Tint = Ink.IsHighlight && Scene.Command.Area() is { } area
            ? new(area, Ink.LabelSize == default ? null : Pieces[^1], Style.Brightness, PreparedInk.HighlightOpacity)
            : null;
        InkBounds = Ink.Bounds(new(LabelAt.X, LabelAt.Y));
    }

    public TimeSpan SinceStart(TimeSpan now) =>
        Started is not { } started ? default : IsCompleted || now - started > Ink!.Duration ? Ink!.Duration : now - started;

    /// <summary>
    /// What a label must keep clear of, in screen pixels: a small shape as a whole, but only the lines of a large one,
    /// because there is room inside.
    /// </summary>
    public IEnumerable<RectD> Taken()
    {
        const int together = 8;
        const double large = 120;
        if (Math.Min(InkBounds.Width, InkBounds.Height) < large * Style.Scale)
        {
            return [Place.Map(InkBounds)];
        }

        return Pieces.Chunk(together).Select(pieces =>
        {
            var (left, top) = (pieces.Min(p => p.X), pieces.Min(p => p.Y));
            return Place.Map(new RectD(left, top, pieces.Max(p => p.Right) - left, pieces.Max(p => p.Bottom) - top));
        });
    }

    private void PlaceLabel(RectD monitor, IReadOnlyList<RectD> taken)
    {
        var place = Place;
        var at = LabelPlacer.Place(Scene.Command, Ink!.LabelSize, place.Back(monitor), [.. taken.Select(place.Back)], Style.Scale);
        LabelAt = new((float)at.X, (float)at.Y);
        ScriptCommand command = Scene.Command switch
        {
            PointedLabel l => l with { At = new(at.X, at.Y) },
            WrittenText t => t with { At = new(at.X, at.Y) },
            var other => other,
        };
        if (command != Scene.Command)
        {
            // The line from a label begins beside its text.
            Scene = Scene with { Command = command };
            Ink.Dispose();
            Ink = Prepare(Scene, Style);
        }
    }

    /// <returns>What it marks, and the point that says which window that is in.</returns>
    private static (RectD Spot, Pt At) SpotOf(ScriptCommand command, PreparedInk ink, RectD monitor)
    {
        const double least = 8, pointed = 12;
        var scale = ink.Style.Scale;
        if (command is WrittenText or PointedLabel { To: null } && ink.Bounds(null) is var text)
        {
            // Nobody knew how long the text would be. It belongs where it begins, also when its end reaches further.
            var moved = LabelPlacer.Onto(monitor, text);
            var middle = moved.Y + (moved.Height / 2);
            return (moved, new(monitor.Contains(new(text.X, middle)) ? text.X : moved.X, middle));
        }

        var spot = command switch
        {
            // What a label points at is what matters. The label itself may lie outside the window.
            PointedLabel { To: { } to } => new RectD(to.X, to.Y, 0, 0).Inflate(pointed * scale),
            _ => command.Area() ?? default,
        };

        // A level line has no height, and nobody can say how much of nothing is visible.
        var (wider, higher) = (Math.Max(0, (least * scale) - spot.Width), Math.Max(0, (least * scale) - spot.Height));
        return (new(spot.X - (wider / 2), spot.Y - (higher / 2), spot.Width + wider, spot.Height + higher),
            new(spot.X + (spot.Width / 2), spot.Y + (spot.Height / 2)));
    }
}
