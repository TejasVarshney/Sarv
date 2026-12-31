using System.Globalization;
using Vortice.Mathematics;

namespace Sarv.Ink;

/// <summary>The pen a drawing is made with.</summary>
/// <param name="Colour">Such as #FF3B6B. A colour that cannot be read gives the normal one.</param>
/// <param name="Scale">The monitor's scaling. Pen 4 and text 26 are for scale 1.</param>
public sealed record InkStyle(string Colour, double Scale)
{
    private const string NormalColour = "#FF3B6B";

    private readonly double? _textSize;
    private readonly double? _lineWidth;

    /// <summary>The size used before drawings knew their monitor. The stage 0 proofs draw with it.</summary>
    internal static readonly InkStyle Normal = new(NormalColour, 1.25);

    internal double PenWidth => 4 * Scale;

    /// <summary>With the scaling already in it, as is <see cref="LineWidth"/>.</summary>
    internal double TextSize { get => _textSize ?? 26 * Scale; init => _textSize = value; }

    /// <summary>Longer text goes on in a new line.</summary>
    internal double LineWidth { get => _lineWidth ?? 900 * Scale; init => _lineWidth = value; }

    internal Color4 Pen
    {
        get
        {
            var digits = IsColour(Colour) ? Colour : NormalColour;
            float Part(int at) => byte.Parse(digits.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255f;
            return new(Part(1), Part(3), Part(5), 1);
        }
    }

    /// <summary>As the page follower sees it, from 0 to 255.</summary>
    internal double Brightness => ((Pen.B * 29) + (Pen.G * 150) + (Pen.R * 77)) * 255 / 256;

    private static bool IsColour(string text) => text.Length == 7 && text[0] == '#' && text.Skip(1).All(char.IsAsciiHexDigit);
}
