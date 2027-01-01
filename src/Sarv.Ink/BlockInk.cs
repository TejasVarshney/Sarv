using System.Numerics;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Vortice;
using Vortice.Direct2D1;
using Vortice.WIC;

namespace Sarv.Ink;

/// <summary>
/// One block of a blackboard, ready to be drawn as often as wanted. <see cref="BlockMaker"/> makes it. Dispose it
/// before the maker.
/// </summary>
public sealed class BlockInk : IDisposable
{
    /// <summary>A long table must not keep anybody waiting. Then the hand is faster.</summary>
    private const double Longest = 6;

    private static readonly TimeSpan Finished = TimeSpan.FromDays(1);

    private readonly IReadOnlyList<BlockPart> _parts;
    private readonly double _scale;
    private readonly double _speed;
    private readonly RawRectF? _clip;

    /// <param name="parts">In the order in which they are drawn. They belong to this block from now on.</param>
    /// <param name="scale">How much the parts and their places are shrunk.</param>
    /// <param name="clip">What reaches out of this is cut off. In the places of the parts, before they are shrunk.</param>
    internal BlockInk(IReadOnlyList<BlockPart> parts, SizeD size, double scale, RectD? clip)
    {
        (_parts, Size, _scale) = (parts, size, scale);
        _clip = clip is { } c ? new((float)c.X, (float)c.Y, (float)c.Right, (float)c.Bottom) : null;
        var seconds = parts.Where(p => !p.IsFound).Max(p => p.Start + p.Duration).TotalSeconds;
        _speed = Math.Max(1, seconds / Longest);
        Duration = TimeSpan.FromSeconds(seconds / _speed);
    }

    /// <summary>All of its ink lies within this. Only an empty frame that is going away for a flatter picture can reach out.</summary>
    public SizeD Size { get; }

    /// <summary>How long it takes to be written in full. Nothing changes after that. A picture that was found adds nothing.</summary>
    public TimeSpan Duration { get; }

    /// <summary>As they are seen, after shrinking.</summary>
    internal IEnumerable<double> TextSizes =>
        _parts.OfType<InkPart>().Where(p => p.Ink.LabelSize != default).Select(p => p.Ink.Style.TextSize * _scale);

    /// <summary>Draws the block as far as the hand has got. The transform of the context counts too.</summary>
    /// <param name="context">The one the block was made with, or another of the same graphics device.</param>
    /// <param name="at">Its top left corner.</param>
    /// <param name="found">How far a picture that was found has come in place of its empty frame, from 0 to 1.</param>
    public void Draw(ID2D1DeviceContext context, Pt at, TimeSpan sinceStart, float opacity, double found = 1)
    {
        if (sinceStart <= TimeSpan.Zero || opacity <= 0)
        {
            return;
        }

        var now = sinceStart >= Duration ? Finished : sinceStart * _speed;
        using var on = context.QueryInterface<ID2D1DeviceContext1>();
        var before = on.Transform;
        var block = Matrix3x2.CreateScale((float)_scale) * Matrix3x2.CreateTranslation((float)at.X, (float)at.Y) * before;
        if (_clip is { } clip)
        {
            on.Transform = block;
            on.PushAxisAlignedClip(clip, AntialiasMode.PerPrimitive);
        }

        foreach (var part in _parts)
        {
            var share = (float)(part.IsFound ? found : part.IsStandIn ? 1 - found : 1);
            if (share > 0 && (part.IsFound || now > part.Start))
            {
                on.Transform = Matrix3x2.CreateTranslation(Vector2.Lerp(part.Before ?? part.At, part.At, (float)found)) * block;
                part.Draw(on, part.IsFound ? Finished : now - part.Start, opacity * part.Strength * share);
            }
        }

        if (_clip is not null)
        {
            on.PopAxisAlignedClip();
        }

        on.Transform = before;
    }

    public void Dispose()
    {
        foreach (var part in _parts)
        {
            part.Dispose();
        }
    }
}

/// <summary>Something in a block that is drawn in one go.</summary>
internal abstract class BlockPart : IDisposable
{
    /// <summary>Its place in the block.</summary>
    public Vector2 At { get; set; }

    /// <summary>Its place while the picture of the block was still missing, if that was another.</summary>
    public Vector2? Before { get; set; }

    /// <summary>When the hand comes to it.</summary>
    public TimeSpan Start { get; set; }

    /// <summary>It comes with the picture that was found, and not from the hand.</summary>
    public bool IsFound { get; init; }

    /// <summary>It goes when the picture comes.</summary>
    public bool IsStandIn { get; init; }

    /// <summary>Less than 1 for what should stay in the background.</summary>
    public float Strength { get; init; } = 1;

    public abstract TimeSpan Duration { get; }

    /// <summary>Where its ink is, seen from <see cref="At"/>.</summary>
    public abstract RectD Area { get; }

    public abstract void Draw(ID2D1DeviceContext1 on, TimeSpan sinceStart, float opacity);

    public abstract void Dispose();
}

/// <summary>A text, a shape, or a shape with its label.</summary>
internal sealed class InkPart : BlockPart
{
    private readonly InkRenderer _pen;
    private readonly Guid _kept;
    private readonly Vector2 _labelAt;

    /// <param name="labelAt">Gets the size of the label.</param>
    public InkPart(InkRenderer pen, ScriptCommand command, int seed, InkStyle style, Func<Vector2, Vector2>? labelAt = null)
    {
        _pen = pen;
        Ink = new(command, seed, style);
        _labelAt = labelAt?.Invoke(Ink.LabelSize) ?? default;
        _kept = pen.Keep(Ink);
        Area = Ink.Bounds(new(_labelAt.X, _labelAt.Y));
    }

    public PreparedInk Ink { get; }

    public override TimeSpan Duration => Ink.Duration;

    public override RectD Area { get; }

    public override void Draw(ID2D1DeviceContext1 on, TimeSpan sinceStart, float opacity) => _pen.Draw(on, _kept, sinceStart, opacity, _labelAt);

    public override void Dispose() => _pen.Forget([_kept]);
}

/// <summary>A typeset formula, which appears from left to right.</summary>
internal sealed class FormulaPart : BlockPart
{
    private const double UnitsPerSecond = 400;
    private const double Shortest = 0.4;
    private const double Longest = 1.5;

    private readonly ID2D1GeometryRealization _shape;
    private readonly ID2D1SolidColorBrush _chalk;
    private readonly Vector2 _corner;

    /// <param name="width">It is shrunk to this.</param>
    public FormulaPart(ID2D1DeviceContext1 context, FormulaInk formula, InkStyle style, double width)
    {
        const float exactness = 0.08f;
        using var shapes = context.Factory;
        using var shape = formula.Shape(shapes);
        var bounds = shape.GetBounds();
        Shrunk = (float)Math.Min(1, width / (bounds.Right - bounds.Left));
        _corner = new(bounds.Left, bounds.Top);
        Area = new(0, 0, (bounds.Right - bounds.Left) * Shrunk, (bounds.Bottom - bounds.Top) * Shrunk);
        Duration = TimeSpan.FromSeconds(Math.Clamp(Area.Width / UnitsPerSecond, Shortest, Longest));
        _chalk = context.CreateSolidColorBrush(style.Pen);
        try
        {
            _shape = context.CreateFilledGeometryRealization(shape, exactness);
        }
        catch
        {
            _chalk.Dispose();
            throw;
        }
    }

    public float Shrunk { get; }

    public override TimeSpan Duration { get; }

    public override RectD Area { get; }

    public override void Draw(ID2D1DeviceContext1 on, TimeSpan sinceStart, float opacity)
    {
        _chalk.Opacity = opacity;
        var isWhole = sinceStart >= Duration;
        if (!isWhole)
        {
            const float edge = 2;
            on.PushAxisAlignedClip(new(-edge, -edge, (float)(Area.Width * (sinceStart / Duration)), (float)Area.Height + edge), AntialiasMode.PerPrimitive);
        }

        on.Transform = Matrix3x2.CreateTranslation(-_corner) * Matrix3x2.CreateScale(Shrunk) * on.Transform;
        on.DrawGeometryRealization(_shape, _chalk);
        if (!isWhole)
        {
            on.PopAxisAlignedClip();
        }
    }

    public override void Dispose()
    {
        _shape.Dispose();
        _chalk.Dispose();
    }
}

/// <summary>A found picture.</summary>
internal sealed class PicturePart : BlockPart
{
    private readonly ID2D1Bitmap1 _bitmap;

    /// <param name="fit">Where it goes, by its width and height.</param>
    public PicturePart(ID2D1DeviceContext context, byte[] png, Func<double, double, RectD> fit)
    {
        // Enough to look at it more closely, without keeping a photo of many megapixels.
        const double sharpness = 2;
        IsFound = true;
        using var pictures = new IWICImagingFactory();
        using var file = new MemoryStream(png);
        using var decoder = pictures.CreateDecoderFromStream(file, DecodeOptions.CacheOnDemand);
        using var first = decoder.GetFrame(0);
        using var plain = pictures.CreateFormatConverter();
        plain.Initialize(first, PixelFormat.Format32bppPBGRA, BitmapDitherType.None, null!, 0, BitmapPaletteType.Custom);
        Area = fit(plain.Size.Width, plain.Size.Height);
        if (plain.Size.Width <= Area.Width * sharpness)
        {
            _bitmap = context.CreateBitmapFromWicBitmap(plain, null);
            return;
        }

        using var smaller = pictures.CreateBitmapScaler();
        smaller.Initialize(plain, (uint)Math.Ceiling(Area.Width * sharpness), (uint)Math.Ceiling(Area.Height * sharpness), Vortice.WIC.BitmapInterpolationMode.Fant);
        _bitmap = context.CreateBitmapFromWicBitmap(smaller, null);
    }

    public override TimeSpan Duration => TimeSpan.Zero;

    public override RectD Area { get; }

    public override void Draw(ID2D1DeviceContext1 on, TimeSpan sinceStart, float opacity) => on.DrawBitmap(
        _bitmap, new((float)Area.X, (float)Area.Y, (float)Area.Right, (float)Area.Bottom),
        opacity, InterpolationMode.MultiSampleLinear, null, null);

    public override void Dispose() => _bitmap.Dispose();
}
