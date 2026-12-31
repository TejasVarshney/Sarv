namespace Sarv.Shell.Logic;

/// <summary>
/// Laptops with two graphics cards often have a driver that puts every app on the faster card, although the other one
/// drives the screen. Each picture then has to cross from one card to the other, and the island moves at 55 pictures a
/// second instead of 165 (measured in stage 1e). WinUI offers no choice of card, but NVIDIA's driver reads one.
/// </summary>
internal static class GraphicsChoice
{
    /// <summary>For this program only: the same as "Run with graphics processor: integrated" in the menu of a file.</summary>
    public const string Variable = "SHIM_MCCOMPAT";
    public const string Integrated = "0x800000000";

    /// <param name="screenCards">The hardware ids of the cards that have a screen, as Windows gives them.</param>
    public static bool AsksForTheScreensCard(IReadOnlyCollection<string> screenCards) =>
        screenCards.Count > 0 && !screenCards.Any(c => c.Contains("VEN_10DE", StringComparison.OrdinalIgnoreCase));
}
