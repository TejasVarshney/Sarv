using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Sarv.Ink;
using Color = Windows.UI.Color;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Sarv.Board;

/// <summary>The colours of the board for the controls over it. They change in place, so nothing has to be made again.</summary>
internal sealed class ChalkBrushes
{
    /// <summary>The hand that writes on the board. It has the letters of Hindi too.</summary>
    public static FontFamily Hand { get; } = new("ms-appx:///Assets/Fonts/Kalam-Regular.ttf#Kalam");

    public SolidColorBrush Board { get; } = new();

    public SolidColorBrush Writing { get; } = new();

    /// <summary>For what is there to be looked up, such as a day.</summary>
    public SolidColorBrush Faint { get; } = new();

    public SolidColorBrush Heading { get; } = new();

    public SolidColorBrush Student { get; } = new();

    /// <summary>What lies over the writing has a ground of its own, or it would look like a part of it.</summary>
    public SolidColorBrush Raised { get; } = new();

    public SolidColorBrush Hover { get; } = new();

    public SolidColorBrush Pressed { get; } = new();

    /// <summary>Takes the writing back behind the list, without hiding it.</summary>
    public SolidColorBrush Veil { get; } = new();

    public bool IsDark { get; private set; }

    public Chalk Chalk
    {
        set
        {
            Board.Color = Colour(value.Board, 1);
            Writing.Color = Colour(value.Text, 0.8);
            Faint.Color = Mixed(value, 0.62);
            Heading.Color = Colour(value.Heading, 1);
            Student.Color = Colour(value.Student, 1);
            Raised.Color = Mixed(value, 0.08);
            Hover.Color = Mixed(value, 0.16);
            Pressed.Color = Mixed(value, 0.26);
            Veil.Color = Colour(value.Board, 0.6);
            IsDark = Board.Color.G < 128;
        }
    }

    /// <summary>Gives a button these colours in every state.</summary>
    /// <param name="ground">While nothing happens to it.</param>
    public void Dress(ButtonBase button, Brush? ground = null)
    {
        var rest = ground ?? new SolidColorBrush(Colors.Transparent);
        var kind = button is ToggleButton ? "ToggleButton" : "Button";
        foreach (var (state, brush) in new[]
        {
            ("", rest), ("PointerOver", Hover), ("Pressed", Pressed), ("Disabled", rest), ("Checked", Hover), ("CheckedPointerOver", Pressed), ("CheckedPressed", Pressed),
        })
        {
            button.Resources[$"{kind}Background{state}"] = brush;
            button.Resources[$"{kind}Foreground{state}"] = Writing;
            button.Resources[$"{kind}BorderBrush{state}"] = rest;
        }

        button.BorderThickness = default;
        (button.FocusVisualPrimaryBrush, button.FocusVisualSecondaryBrush) = (Writing, Board);
    }

    /// <summary>Strokes of chalk.</summary>
    /// <param name="strokes">In the language of XAML's paths.</param>
    public static Path Drawn(string strokes, Brush chalk, double width) => new()
    {
        Data = (Geometry)XamlReader.Load($"<Geometry xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>{strokes}</Geometry>"),
        Stroke = chalk, StrokeThickness = width, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
    };

    private static Color Colour(string text, double opacity)
    {
        var colour = new InkStyle(text, 1).Pen;
        static byte Part(double share) => (byte)Math.Round(share * 255);
        return Color.FromArgb(Part(opacity), Part(colour.R), Part(colour.G), Part(colour.B));
    }

    /// <summary>The colour of the board with this much chalk on it.</summary>
    private static Color Mixed(Chalk chalk, double share)
    {
        var (board, text) = (Colour(chalk.Board, 1), Colour(chalk.Text, 1));
        byte Part(byte from, byte to) => (byte)Math.Round(from + ((to - from) * share));
        return Color.FromArgb(255, Part(board.R, text.R), Part(board.G, text.G), Part(board.B, text.B));
    }
}
