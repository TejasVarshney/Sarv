using System.Numerics;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Seeing;
using Sarv.Ink;
using Vortice.Direct2D1;
using Vortice.WIC;

namespace Sarv.Overlay;

/// <summary>Puts the drawings of a saved page on its picture, with the same pen and the same places for labels as on the screen.</summary>
public static class SavedPicture
{
    private static readonly TimeSpan Finished = TimeSpan.FromHours(1);

    /// <param name="colour">The pen's colour, as in the settings.</param>
    /// <param name="scale">The scaling of the monitor that the picture shows.</param>
    /// <returns>A PNG.</returns>
    public static byte[] Make(SavedPage page, string colour, double scale)
    {
        using var pictures = new IWICImagingFactory();
        using var bitmap = pictures.CreateBitmap((uint)page.Width, (uint)page.Height, PixelFormat.Format32bppPBGRA, BitmapCreateCacheOption.CacheOnLoad);
        using (var factory = D2D1.D2D1CreateFactory<ID2D1Factory1>())
        using (var target = factory.CreateWicBitmapRenderTarget(bitmap, new RenderTargetProperties()))
        using (var context = target.QueryInterface<ID2D1DeviceContext>())
        {
            using var file = new MemoryStream(page.Png);
            using var decoder = pictures.CreateDecoderFromStream(file, DecodeOptions.CacheOnLoad);
            using var first = decoder.GetFrame(0);
            using var plain = pictures.CreateFormatConverter();
            plain.Initialize(first, PixelFormat.Format32bppPBGRA, BitmapDitherType.None, null!, 0, BitmapPaletteType.Custom);
            using var under = context.CreateBitmapFromWicBitmap(plain);
            context.BeginDraw();
            context.DrawBitmap(under);
            Draw(context, page, new(colour, scale));
            context.EndDraw().CheckError();
        }

        using var png = new MemoryStream();
        using (var encoder = pictures.CreateEncoder(ContainerFormat.Png))
        {
            encoder.Initialize(png, BitmapEncoderCacheOption.NoCache);
            using var frame = encoder.CreateNewFrame(out var options);
            options?.Dispose();
            frame.Initialize(null);
            frame.SetSize((uint)page.Width, (uint)page.Height);
            frame.WriteSource(bitmap);
            frame.Commit();
            encoder.Commit();
        }

        return png.ToArray();
    }

    private static void Draw(ID2D1DeviceContext context, SavedPage page, InkStyle style)
    {
        var bounds = new RectD(0, 0, page.Width, page.Height);
        var picture = new ScreenPicture(
            new([], page.Width, page.Height), new(bounds, page.Width, page.Height), new("saved", bounds, style.Scale, true), new([], 0, 0), [], Task.FromResult(page.Png));
        using var pen = new InkRenderer(context, style);
        var before = new List<StageItem>();
        foreach (var command in page.Commands)
        {
            var item = new StageItem(default, command, picture, style, default);
            item.Prepared(StageItem.Prepare(item.Scene, style));
            item.Start(default, bounds, [.. before.SelectMany(b => b.Taken())]);
            pen.Draw(item.Scene, Finished, 1, item.LabelAt);
            before.Add(item);
        }

        before.ForEach(b => b.Ink!.Dispose());
        context.Transform = Matrix3x2.Identity;
    }
}
