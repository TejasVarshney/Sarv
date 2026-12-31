using Sarv.Core.Geometry;

namespace Sarv.Core.Seeing;

/// <summary>Finds buttons, menus and other things that Windows knows the name of.</summary>
public interface IElementFinder
{
    /// <summary>
    /// The edges, as they are now in screen pixels, of the thing with this name that is nearest to
    /// <paramref name="near"/>. Null when there is none, or when finding it took over 150 ms.
    /// </summary>
    Task<RectD?> FindAsync(string name, RectD near, CancellationToken ct);
}
