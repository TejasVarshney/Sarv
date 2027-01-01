using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.Core.Boards;

/// <summary>
/// Where the blocks of a board are. They flow down a column, then to the next column, then to the next page. All places
/// count from the top left corner of the first page.
/// </summary>
public static class BoardLayout
{
    /// <summary>The width of a column.</summary>
    public const double Column = 560;

    /// <summary>The space between columns.</summary>
    public const double Gap = 48;

    /// <summary>The space at the edges of a page.</summary>
    public const double Margin = 64;

    /// <summary>The space between a block and the one below it.</summary>
    public const double Between = 24;

    // A heading at the bottom, with what it is about on the next column, helps nobody. Most tables and steps fit into this.
    private const double LeastBelowHeading = 240;

    public static int Columns(SizeD page) => Math.Max(1, (int)((page.Width - (2 * Margin) + Gap) / (Column + Gap)));

    /// <summary>
    /// How wide all columns of a page are together, with the gaps between them. They begin at <see cref="Margin"/>, and what
    /// is left of the page is at their right. Whoever shows a page puts them in the middle with this.
    /// </summary>
    public static double ColumnsWidth(SizeD page) => (Columns(page) * (Column + Gap)) - Gap;

    /// <summary>
    /// The area of every block, by its id. Pinned ones are where the student put them, also on top of each other. No
    /// flowing one touches any other.
    /// </summary>
    public static IReadOnlyDictionary<string, RectD> Place(
        IReadOnlyList<BoardBlock> blocks, Func<BoardBlock, SizeD> size, SizeD page)
    {
        // Without a height, the next page would be no way out.
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(page.Height);
        var places = new Dictionary<string, RectD>();
        foreach (var block in blocks)
        {
            if (block.PinnedAt is { } at)
            {
                var (width, height) = size(block);
                places[block.Id] = new(at.X, at.Y, width, height);
            }
        }

        var columns = Columns(page);
        var column = 0; // Counts on over the pages.
        var y = Margin;
        foreach (var block in blocks.Where(b => b.PinnedAt is null))
        {
            var (width, height) = size(block);
            while (true)
            {
                var startOfPage = column / columns * page.Height;
                var top = startOfPage + Margin;
                y = Math.Max(y, top);

                // At the top of a column there is no better place for one that is too high for any.
                var room = startOfPage + page.Height - Margin - y;
                if (y > top && (height > room || (block.Content is BoardText { Kind: BoardTextKind.Heading } && room - height < LeastBelowHeading)))
                {
                    column++;
                    y = 0;
                    continue;
                }

                // Not only pinned ones are in the way: one higher than a page reaches into the next.
                var area = new RectD(Margin + (column % columns * (Column + Gap)), y, width, height);
                if (places.Values.FirstOrDefault(p => p.Intersect(area).Width > 0) is { Width: > 0 } inTheWay)
                {
                    y = inTheWay.Bottom + Between;
                    continue;
                }

                places[block.Id] = area;
                y = area.Bottom + Between;
                break;
            }
        }

        return places;
    }
}
