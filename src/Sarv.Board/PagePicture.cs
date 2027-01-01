using System.Buffers.Binary;
using System.Text;
using Sarv.Core.Boards;
using SharpGen.Runtime.Win32;
using Vortice.WIC;

namespace Sarv.Board;

/// <summary>One page of a board as a picture.</summary>
/// <param name="Pixels">Four bytes for each: blue, green, red, and one that is always full.</param>
public sealed record PagePicture(int Width, int Height, byte[] Pixels)
{
    /// <summary>Chalk has thin lines of strong colours, which more saving would make grey and blurred.</summary>
    private const float Quality = 0.93f;

    /// <summary>With the <see cref="ExportMark"/> in it.</summary>
    public byte[] Png()
    {
        // A PNG begins with 8 bytes of its own and the 25 of its header. A comment may come right after those.
        const int header = 33;
        var png = Encode(ContainerFormat.Png, null);
        return [.. png.AsSpan(0, header), .. Comment($"Software\0{ExportMark.Words}"), .. png.AsSpan(header)];
    }

    public byte[] Jpeg() => Encode(ContainerFormat.Jpeg, options =>
    {
        options.Set("ImageQuality", Quality);
        options.Set("JpegYCrCbSubsampling", (byte)JpegYCrCbSubsamplingOption.JpegYCrCbSubsampling444);
    });

    /// <summary>A part of a PNG: how long it is, its kind, what it says, and a sum to check it with.</summary>
    private static byte[] Comment(string text)
    {
        byte[] part = [.. "tEXt"u8, .. Encoding.ASCII.GetBytes(text)];
        var sum = uint.MaxValue;
        foreach (var one in part)
        {
            sum ^= one;
            for (var bit = 0; bit < 8; bit++)
            {
                sum = (sum & 1) == 0 ? sum >> 1 : (sum >> 1) ^ 0xEDB88320;
            }
        }

        var (length, check) = (new byte[4], new byte[4]);
        BinaryPrimitives.WriteInt32BigEndian(length, part.Length - 4);
        BinaryPrimitives.WriteUInt32BigEndian(check, ~sum);
        return [.. length, .. part, .. check];
    }

    private unsafe byte[] Encode(ContainerFormat format, Action<IPropertyBag2>? choose)
    {
        // Every program reads this one, also in a PDF.
        var colours = PixelFormat.Format24bppBGR;
        using var pictures = new IWICImagingFactory();
        using var to = new MemoryStream();
        fixed (byte* pixels = Pixels)
        {
            using var bitmap = pictures.CreateBitmapFromMemory((uint)Width, (uint)Height, PixelFormat.Format32bppBGR, (uint)(Width * 4), (uint)Pixels.Length, (nint)pixels);
            using var plain = pictures.CreateFormatConverter();
            plain.Initialize(bitmap, colours, BitmapDitherType.None, null!, 0, BitmapPaletteType.Custom);
            using var encoder = pictures.CreateEncoder(format);
            encoder.Initialize(to, BitmapEncoderCacheOption.NoCache);
            using var frame = encoder.CreateNewFrame(out var options);
            using (options)
            {
                if (options is not null)
                {
                    choose?.Invoke(options);
                }

                frame.Initialize(options);
            }

            frame.SetSize((uint)Width, (uint)Height);
            frame.SetPixelFormat(colours);
            frame.WriteSource(plain);
            frame.Commit();
            encoder.Commit();
        }

        return to.ToArray();
    }
}
