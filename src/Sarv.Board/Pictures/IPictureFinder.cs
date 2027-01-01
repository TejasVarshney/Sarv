using Sarv.Core.Boards;

namespace Sarv.Board.Pictures;

/// <summary>Finds what a picture on the board is to show. Any thread may use it.</summary>
public interface IPictureFinder
{
    /// <param name="search">The title of an article.</param>
    /// <param name="caption">What will stand below the picture. It helps to choose, and is sent nowhere.</param>
    /// <returns>Null when there is none, or when it cannot be had now.</returns>
    Task<PictureData?> FindAsync(string search, string caption, CancellationToken ct);
}
