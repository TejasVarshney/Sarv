using System.Globalization;
using System.Numerics;
using Sarv.Core.Geometry;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace Sarv.Proof.Pictures;

/// <summary>Simple shapes and text for test pictures. Colours are RRGGBB. What it draws, it can also say the place of.</summary>
internal sealed class Canvas(ID2D1DeviceContext context) : IDisposable
{
    private readonly IDWriteFactory _writing = DWrite.DWriteCreateFactory<IDWriteFactory>();

    public RectD Box(double x, double y, double w, double h, string? fill, string? edge = null, float width = 3, float corner = 0)
    {
        var shape = new RoundedRectangle(new System.Drawing.RectangleF((float)x, (float)y, (float)w, (float)h), corner, corner);
        Fill(fill, brush => context.FillRoundedRectangle(shape, brush));
        Fill(edge, brush => context.DrawRoundedRectangle(shape, brush, width));
        return new(x, y, w, h);
    }

    /// <param name="cx">Centre.</param>
    public RectD Oval(double cx, double cy, double rx, double ry, string? fill, string? edge = null, float width = 3)
    {
        var shape = new Ellipse(new((float)cx, (float)cy), (float)rx, (float)ry);
        Fill(fill, brush => context.FillEllipse(shape, brush));
        Fill(edge, brush => context.DrawEllipse(shape, brush, width));
        return new(cx - rx, cy - ry, 2 * rx, 2 * ry);
    }

    public RectD Line(string colour, float width, params (double X, double Y)[] points)
    {
        Fill(colour, brush =>
        {
            for (var i = 1; i < points.Length; i++)
            {
                context.DrawLine(At(points[i - 1]), At(points[i]), brush, width);
            }
        });
        return Around(points);
    }

    public RectD Arrow(string colour, float width, params (double X, double Y)[] points)
    {
        var (from, to) = (At(points[^2]), At(points[^1]));
        var back = Vector2.Normalize(from - to) * width * 4;
        var side = new Vector2(-back.Y, back.X) * 0.6f;
        Line(colour, width, points);
        Shape(colour, null, 0, (to.X, to.Y), (to.X + back.X + side.X, to.Y + back.Y + side.Y), (to.X + back.X - side.X, to.Y + back.Y - side.Y));
        return Around(points);
    }

    /// <summary>A closed shape with straight sides.</summary>
    public RectD Shape(string? fill, string? edge, float width, params (double X, double Y)[] points)
    {
        using var path = context.Factory.CreatePathGeometry();
        using (var sink = path.Open())
        {
            sink.BeginFigure(At(points[0]), FigureBegin.Filled);
            foreach (var point in points.Skip(1))
            {
                sink.AddLine(At(point));
            }

            sink.EndFigure(FigureEnd.Closed);
            sink.Close();
        }

        Fill(fill, brush => context.FillGeometry(path, brush));
        Fill(edge, brush => context.DrawGeometry(path, brush, width));
        return Around(points);
    }

    /// <returns>The place of the letters themselves, without the empty space above and below them.</returns>
    public RectD Text(double x, double y, string text, float size, string colour = "202124", bool bold = false, string font = "Segoe UI")
    {
        // Segoe UI has no Hindi letters; Windows then takes them from Nirmala UI by itself.
        using var format = _writing.CreateTextFormat(
            font, null, bold ? FontWeight.Bold : FontWeight.Normal, Vortice.DirectWrite.FontStyle.Normal, FontStretch.Normal, size, "en-us");
        using var layout = _writing.CreateTextLayout(text, format, 4000, 400);
        Fill(colour, brush => context.DrawTextLayout(new((float)x, (float)y), layout, brush));
        var overhang = layout.OverhangMetrics;
        return new(x - overhang.Left, y - overhang.Top, 4000 + overhang.Right + overhang.Left, 400 + overhang.Bottom + overhang.Top);
    }

    /// <summary>Text with its middle at this place.</summary>
    public RectD Centred(double cx, double cy, string text, float size, string colour = "202124", bool bold = false)
    {
        using var format = _writing.CreateTextFormat(
            "Segoe UI", null, bold ? FontWeight.Bold : FontWeight.Normal, Vortice.DirectWrite.FontStyle.Normal, FontStretch.Normal, size, "en-us");
        using var layout = _writing.CreateTextLayout(text, format, 4000, 400);
        return Text(cx - (layout.Metrics.Width / 2), cy - (layout.Metrics.Height / 2), text, size, colour, bold);
    }

    public void Dispose() => _writing.Dispose();

    private static RectD Around((double X, double Y)[] points)
    {
        var (left, top) = (points.Min(p => p.X), points.Min(p => p.Y));
        return new(left, top, points.Max(p => p.X) - left, points.Max(p => p.Y) - top);
    }

    private static Vector2 At((double X, double Y) point) => new((float)point.X, (float)point.Y);

    private void Fill(string? colour, Action<ID2D1SolidColorBrush> draw)
    {
        if (colour is null)
        {
            return;
        }

        float Part(int from) => int.Parse(colour.AsSpan(from, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255f;
        using var brush = context.CreateSolidColorBrush(new Color4(Part(0), Part(2), Part(4), 1));
        draw(brush);
    }
}
