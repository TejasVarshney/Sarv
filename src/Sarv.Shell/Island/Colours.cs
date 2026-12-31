using Sarv.Shell.Logic;
using Windows.UI;

namespace Sarv.Shell.Island;

internal static class Colours
{
    /// <summary>The student's pen, as saved in the settings.</summary>
    public static Color Parse(string saved)
    {
        var colour = PenColours.Read(saved);
        return Color.FromArgb(255, (byte)(colour >> 16), (byte)(colour >> 8), (byte)colour);
    }
}
