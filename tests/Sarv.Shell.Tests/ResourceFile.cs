using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Tests;

/// <summary>The app's English texts, read from the file that the app is built with.</summary>
internal static class ResourceFile
{
    private static readonly Lazy<Dictionary<string, string>> Texts = new(() =>
        XDocument.Load(Path.Combine(Folder(), "..", "..", "src", "Sarv.Shell", "Strings", "en-US", "Resources.resw"))
            .Root!.Elements("data").ToDictionary(d => d.Attribute("name")!.Value, d => d.Element("value")!.Value));

    public static IReadOnlyDictionary<string, string> All => Texts.Value;

    public static void Use() => Logic.Texts.Source = name => All[name];

    private static string Folder([CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;
}
