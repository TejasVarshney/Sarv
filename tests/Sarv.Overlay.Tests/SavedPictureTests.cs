using System.Runtime.InteropServices;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Windows;
using Vortice.WIC;

namespace Sarv.Overlay.Tests;

/// <summary>In memory, without a window or the screen.</summary>
public class SavedPictureTests
{
    private const int Width = 640, Height = 400;

    [Fact]
    public void The_drawings_are_on_the_picture_and_the_rest_is_as_it_was()
    {
        var made = Load(SavedPicture.Make(Page(new Circle(new(320, 200), 80, 50, "Nucleus", null)), "#FF0000", 1));
        Assert.True(HasInk(made, new(230, 180, 20, 40)));
        Assert.True(HasInk(made, new(390, 180, 20, 40)));
        Assert.True(HasInk(made, new(260, 100, 120, 48)), "its label");
        Assert.False(HasInk(made, new(0, 300, Width, 100)));
        Assert.Equal((90, 90, 90), At(made, 5, 395));
    }

    [Fact]
    public void Two_labels_do_not_lie_on_each_other()
    {
        Circle Same(string label) => new(new(320, 200), 60, 40, label, null);
        var one = Load(SavedPicture.Make(Page(Same("Aaaa")), "#FF0000", 1));
        var two = Load(SavedPicture.Make(Page(Same("Aaaa"), Same("Bbbb")), "#FF0000", 1));
        Assert.True(HasInk(one, new(250, 100, 140, 55)));
        Assert.False(HasInk(one, new(250, 246, 140, 55)));
        Assert.True(HasInk(two, new(250, 246, 140, 55)), "the second one goes below");
    }

    private static SavedPage Page(params ScriptCommand[] commands)
    {
        var grey = Enumerable.Repeat((byte)90, Width * Height * 4).ToArray();
        return new(new CapturedFrame(grey, Width, Height, Width * 4, new("test", new(0, 0, Width, Height), 1, true)).ToPng(Width, Height), Width, Height, commands);
    }

    private static byte[] Load(byte[] png)
    {
        using var factory = new IWICImagingFactory();
        using var file = new MemoryStream(png);
        using var decoder = factory.CreateDecoderFromStream(file, DecodeOptions.CacheOnLoad);
        using var frame = decoder.GetFrame(0);
        using var plain = factory.CreateFormatConverter();
        plain.Initialize(frame, PixelFormat.Format32bppBGR, BitmapDitherType.None, null!, 0, BitmapPaletteType.Custom);
        Assert.Equal((Width, Height), (plain.Size.Width, plain.Size.Height));
        var pixels = new byte[Width * Height * 4];
        var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        plain.CopyPixels(Width * 4, (uint)pixels.Length, pin.AddrOfPinnedObject());
        pin.Free();
        return pixels;
    }

    private static (int R, int G, int B) At(byte[] picture, int x, int y) =>
        (picture[(((y * Width) + x) * 4) + 2], picture[(((y * Width) + x) * 4) + 1], picture[((y * Width) + x) * 4]);

    private static bool HasInk(byte[] picture, RectD area)
    {
        for (var y = (int)area.Y; y < area.Bottom; y++)
        {
            for (var x = (int)area.X; x < area.Right; x++)
            {
                if (At(picture, x, y) is { R: > 180, G: < 60 })
                {
                    return true;
                }
            }
        }

        return false;
    }
}
