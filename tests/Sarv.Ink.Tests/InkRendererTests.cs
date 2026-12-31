using System.Numerics;
using System.Runtime.InteropServices;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Vortice.Direct2D1;
using Vortice.WIC;

namespace Sarv.Ink.Tests;

/// <summary>Draws into memory, without a window or a graphics card.</summary>
public sealed class InkRendererTests : IDisposable
{
    private const int Width = 600, Height = 400;
    private static readonly InkStyle Style = new("#FF0000", 1);
    private static readonly TimeSpan Later = TimeSpan.FromMinutes(1);

    private readonly IWICImagingFactory _pictures = new();
    private readonly IWICBitmap _bitmap;
    private readonly ID2D1Factory1 _factory = D2D1.D2D1CreateFactory<ID2D1Factory1>();
    private readonly ID2D1RenderTarget _target;
    private readonly ID2D1DeviceContext _context;

    public InkRendererTests()
    {
        _bitmap = _pictures.CreateBitmap(Width, Height, PixelFormat.Format32bppPBGRA, BitmapCreateCacheOption.CacheOnLoad);
        _target = _factory.CreateWicBitmapRenderTarget(_bitmap, new RenderTargetProperties());
        _context = _target.QueryInterface<ID2D1DeviceContext>();
    }

    [Fact]
    public void Forget_frees_what_was_prepared()
    {
        using var ink = new InkRenderer(_context, Style);
        for (var i = 0; i < 1000; i++)
        {
            var item = Item(new Circle(new(100, 100), 40, 40, "a", null));
            ink.Duration(item);
            ink.Forget([item.Id, Guid.NewGuid()]);
        }

        Assert.Equal(0, ink.Prepared);
    }

    [Fact]
    public void The_factory_reference_is_released_once()
    {
        int Held()
        {
            Marshal.AddRef(_factory.NativePointer);
            return Marshal.Release(_factory.NativePointer);
        }

        void DrawSome()
        {
            using var ink = new InkRenderer(_context, Style);
            for (var i = 0; i < 20; i++)
            {
                var item = Item(new Circle(new(300, 200), 100, 80, "Cell", null));
                Paint(() => ink.Draw(item, TimeSpan.FromSeconds(0.3 * (i % 3)), 1, new(250, 40)));
            }
        }

        // What Direct2D keeps for itself after the first time is not ours.
        DrawSome();
        var before = Held();
        DrawSome();
        Assert.Equal(before, Held());
    }

    [Fact]
    public void The_drawing_grows_until_it_is_whole()
    {
        using var ink = new InkRenderer(_context, Style);
        var item = Item(new Circle(new(300, 200), 100, 80, "Cell", null));
        var length = ink.Duration(item);
        var painted = new[] { 0, 0.2, 0.5, 0.8, 1, 5 }.Select(share => Paint(() => ink.Draw(item, length * share, 1, new(250, 40))).Count(p => p > 0)).ToArray();
        Assert.Equal(0, painted[0]);
        Assert.True(painted[1] > 0 && painted[2] > painted[1] && painted[3] > painted[2] && painted[4] >= painted[3], string.Join(", ", painted));
        Assert.InRange(painted[5] / (double)painted[4], 0.98, 1.02);
    }

    /// <summary>Where the circle passes its own start, or a box turns, one coat of ink must not look darker than another.</summary>
    [Fact]
    public void A_faint_drawing_is_equally_faint_everywhere()
    {
        using var ink = new InkRenderer(_context, Style);
        foreach (ScriptCommand shape in new ScriptCommand[] { new Circle(new(300, 200), 100, 80, null, null), new Box(new(100, 100, 300, 200), false, null, null) })
        {
            var item = Item(shape);
            foreach (var at in new[] { ink.Duration(item) * 0.99, Later })
            {
                Assert.InRange(Paint(() => ink.Draw(item, at, 0.25f, default)).Max(), 62, 66);
            }
        }
    }

    [Fact]
    public void The_label_goes_where_it_was_placed()
    {
        using var ink = new InkRenderer(_context, Style);
        var item = Item(new Circle(new(100, 100), 30, 30, "Nucleus", null));
        var size = ink.LabelSize(item);
        var painted = Paint(() => ink.Draw(item, Later, 1, new(400, 300)));
        Assert.True(Inside(painted, new(400, 300, size.X, size.Y)) > 100);
        Assert.Equal(painted.Count(p => p > 0), Inside(painted, new(395, 295, size.X + 10, size.Y + 10)) + Inside(painted, new(60, 60, 80, 80)));
    }

    /// <summary>The stage 0 proofs still draw this way.</summary>
    [Fact]
    public void Without_a_style_or_a_place_the_label_is_above()
    {
        using var ink = new InkRenderer(_context);
        var painted = Paint(() => ink.Draw(Item(new Circle(new(300, 200), 60, 60, "Nucleus", null)), Later, 1));
        Assert.True(Inside(painted, new(200, 90, 200, 45)) > 100);
    }

    public void Dispose()
    {
        _context.Dispose();
        _target.Dispose();
        _factory.Dispose();
        _bitmap.Dispose();
        _pictures.Dispose();
    }

    private static SceneItem Item(ScriptCommand command) => new(Guid.NewGuid(), Guid.NewGuid(), command, null);

    private static int Inside(byte[] painted, RectD area) =>
        painted.Where((p, i) => p > 0 && area.Contains(new(i % Width, i / Width))).Count();

    /// <summary>How much ink there is at each pixel.</summary>
    private unsafe byte[] Paint(Action draw)
    {
        _context.BeginDraw();
        _context.Clear(new Vortice.Mathematics.Color4(0, 0, 0, 0));
        draw();
        _context.EndDraw().CheckError();
        var pixels = new byte[Width * Height * 4];
        fixed (byte* to = pixels)
        {
            _bitmap.CopyPixels(Width * 4, (uint)pixels.Length, (nint)to);
        }

        return [.. Enumerable.Range(0, Width * Height).Select(i => pixels[(i * 4) + 3])];
    }
}
