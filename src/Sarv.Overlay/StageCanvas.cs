using System.Numerics;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Ink;
using Vortice.Direct2D1;

namespace Sarv.Overlay;

/// <summary>One drawing as it is to be shown at a moment.</summary>
/// <param name="LabelAt">In the pixels of the picture it was made on, like the item.</param>
/// <param name="Scale">Every point is scaled and then shifted to get to where it is on the screen now.</param>
internal sealed record InkedItem(SceneItem Item, InkStyle Style, TimeSpan SinceStart, float Opacity, Vector2 LabelAt, double Scale, Pt Shift);

/// <summary>Shows drawings on one monitor.</summary>
internal interface IStageCanvas : IDisposable
{
    /// <summary>The monitor changed, came, went, or lost what was drawn. Comes on any thread.</summary>
    event Action? MonitorChanged;

    /// <summary>Replaces everything shown, and waits for the screen's next refresh.</summary>
    void Render(IReadOnlyList<InkedItem> items);

    /// <summary>These will not come again.</summary>
    void Forget(IReadOnlyList<Guid> gone);

    void Show();

    void Hide();

    /// <summary>Any thread may call it, also during <see cref="Render"/>.</summary>
    void SetExcludedFromCapture(bool excluded);
}

/// <summary>Draws on an <see cref="OverlayWindow"/>.</summary>
internal sealed class OverlayCanvas(OverlayWindow overlay) : IStageCanvas
{
    // One for each kind of pen. Drawings of a monitor with another scale keep the pen they were made with.
    private readonly Dictionary<InkStyle, InkRenderer> _pens = [];
    private ID2D1DeviceContext? _madeFor;

    public event Action? MonitorChanged
    {
        add => overlay.MonitorChanged += value;
        remove => overlay.MonitorChanged -= value;
    }

    public void Render(IReadOnlyList<InkedItem> items) => overlay.Render(context =>
    {
        if (!ReferenceEquals(_madeFor, context))
        {
            PutPensAway();
            _madeFor = context;
        }

        var monitor = overlay.Monitor.Bounds;
        foreach (var item in items)
        {
            if (!_pens.TryGetValue(item.Style, out var pen))
            {
                _pens[item.Style] = pen = new(context, item.Style);
            }

            context.Transform = Matrix3x2.CreateScale((float)item.Scale)
                * Matrix3x2.CreateTranslation((float)(item.Shift.X - monitor.X), (float)(item.Shift.Y - monitor.Y));
            pen.Draw(item.Item, item.SinceStart, item.Opacity, item.LabelAt);
        }

        context.Transform = Matrix3x2.Identity;
    });

    public void Forget(IReadOnlyList<Guid> gone)
    {
        foreach (var pen in _pens.Values)
        {
            pen.Forget(gone);
        }
    }

    public void Show() => overlay.Show();

    public void Hide() => overlay.Hide();

    public void SetExcludedFromCapture(bool excluded) => overlay.SetExcludedFromCapture(excluded);

    public void Dispose()
    {
        PutPensAway();
        overlay.Dispose();
    }

    private void PutPensAway()
    {
        foreach (var pen in _pens.Values)
        {
            pen.Dispose();
        }

        _pens.Clear();
    }
}
