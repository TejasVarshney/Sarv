using System.Text;

namespace Sarv.Core.Boards;

/// <summary>
/// Exported boards lie in a folder where the student may keep files of their own, under names that can be anything. So each
/// has this written inside, near its beginning, and "Delete everything" takes only those.
/// </summary>
public static class ExportMark
{
    public const string Words = "Exported from a Sarv board";

    /// <summary>At the end of the name while one is being written.</summary>
    public const string Unfinished = ".sarv-export";

    /// <summary>In both kinds of files the mark is among the first hundred bytes. The rest is room for a kind to come.</summary>
    private const int Beginning = 1024;

    /// <exception cref="IOException">Another program holds the file.</exception>
    public static bool IsIn(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var beginning = new byte[Beginning];
        return beginning.AsSpan(0, file.ReadAtLeast(beginning, Beginning, throwOnEndOfStream: false)).IndexOf(Encoding.ASCII.GetBytes(Words)) >= 0;
    }
}
