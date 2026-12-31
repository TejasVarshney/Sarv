namespace Sarv.AI.Tutoring;

/// <summary>
/// The instruction files in the folder skills, which are built into this library. A part whose heading begins with
/// "Only for" is left out unless it is asked for.
/// </summary>
internal static class Skills
{
    private const string Conditional = "## Only for ";

    /// <param name="only">The conditional parts to keep, by what follows "Only for".</param>
    public static string Read(string name, params string[] only)
    {
        var kept = new List<string>();
        var isKept = true;
        foreach (var line in Body(name))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                isKept = !line.StartsWith(Conditional, StringComparison.Ordinal);
                if (!isKept && only.Contains(line[Conditional.Length..]))
                {
                    // Its heading would only tell the AI that there are others.
                    isKept = true;
                    continue;
                }
            }

            // Empty lines are for people.
            if (isKept && line.Length > 0)
            {
                kept.Add(line);
            }
        }

        return string.Join('\n', kept);
    }

    /// <summary>Everything after the name and description at the top, which only say when to use the file.</summary>
    private static IEnumerable<string> Body(string name)
    {
        // The build writes the folder as Windows does.
        var file = typeof(Skills).Assembly.GetManifestResourceNames().Single(n => n.Replace('\\', '/') == $"skills/{name}/SKILL.md");
        using var reader = new StreamReader(typeof(Skills).Assembly.GetManifestResourceStream(file)!);
        return reader.ReadToEnd().ReplaceLineEndings("\n").Split('\n').Skip(1).SkipWhile(line => line != "---").Skip(1).ToList();
    }
}
