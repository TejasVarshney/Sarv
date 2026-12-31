using System.Text.RegularExpressions;

namespace Sarv.AI.Programs;

/// <summary>Finds an agent such as Claude Code, whichever way the student installed it.</summary>
internal static partial class ProgramFinder
{
    /// <param name="path">Folders to look in, separated as in PATH; null for this PC's own.</param>
    /// <param name="home">The student's folder; null for the real one.</param>
    /// <returns>Null when it is not installed, or only in a way we do not know.</returns>
    public static ProgramStart? Find(string name, string? path = null, string? home = null)
    {
        path ??= Environment.GetEnvironmentVariable("PATH") ?? "";
        home ??= Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        // A folder that is not a full path would mean a different place each time.
        var folders = path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(folder => folder.Trim('"'))
            .Where(Path.IsPathFullyQualified)
            .ToList();

        return FirstFile([.. folders, Path.Combine(home, ".local", "bin")], $"{name}.exe") is { } program ? new(program, [])
            : FirstFile(folders, $"{name}.cmd") is { } script ? ReadScript(script, folders)
            : null;
    }

    /// <summary>
    /// What a script written by npm starts. The script itself is never run: Windows' command interpreter would read
    /// parts of our arguments as commands.
    /// </summary>
    private static ProgramStart? ReadScript(string script, IReadOnlyList<string> folders)
    {
        string[] lines;
        try
        {
            lines = File.ReadAllLines(script);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        var start = lines.Select(line => StartLine().Match(line)).FirstOrDefault(m => m.Success);
        if (start is null)
        {
            return null;
        }

        var here = Path.GetDirectoryName(script)!;
        var target = Path.GetFullPath(Path.Combine(here, start.Groups["target"].Value));
        if (!File.Exists(target))
        {
            return null;
        }

        return !start.Groups["node"].Success ? new(target, [])
            : FirstFile([here, .. folders], "node.exe") is { } node ? new(node, [target])
            : null;
    }

    private static string? FirstFile(IEnumerable<string> folders, string name) =>
        folders.Select(folder => Path.Combine(folder, name)).FirstOrDefault(File.Exists);

    [GeneratedRegex("""(^|&)\s*((?<node>"%_prog%")\s+"%dp0%\\(?<target>[^"%]+\.[cm]?js)"|"%dp0%\\(?<target>[^"%]+\.exe)")\s+%\*\s*$""", RegexOptions.IgnoreCase)]
    private static partial Regex StartLine();
}
