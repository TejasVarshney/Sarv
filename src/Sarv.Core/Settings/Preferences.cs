using System.Collections;

namespace Sarv.Core.Settings;

/// <summary>
/// The value of <see cref="SarvSettings.Preferences"/>. Lists are equal only to themselves, and settings with the same
/// content must be equal. So this compares what the lines say.
/// </summary>
internal sealed class Preferences(IEnumerable<string?> lines) : IReadOnlyList<string>, IEquatable<Preferences>
{
    public const int Most = 10;
    public const int MostCharacters = 200;

    private readonly string[] _lines = [.. lines.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => Short(l!)).Distinct(StringComparer.OrdinalIgnoreCase).TakeLast(Most)];

    public int Count => _lines.Length;

    public string this[int index] => _lines[index];

    public bool Equals(Preferences? other) => other is not null && _lines.SequenceEqual(other._lines);

    public override bool Equals(object? obj) => Equals(obj as Preferences);

    public override int GetHashCode() => _lines.Aggregate(0, HashCode.Combine);

    public IEnumerator<string> GetEnumerator() => _lines.AsEnumerable().GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private static string Short(string text)
    {
        var line = text.ReplaceLineEndings(" ").Trim();

        // Half an emoji could not be saved.
        return line.Length <= MostCharacters ? line : line[..(char.IsHighSurrogate(line[MostCharacters - 1]) ? MostCharacters - 1 : MostCharacters)].TrimEnd();
    }
}
