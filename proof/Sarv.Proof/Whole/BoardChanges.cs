using System.Text.RegularExpressions;
using Sarv.Core.Settings;
using Sarv.Proof.Boards;
using Sarv.Proof.Island;
using Sarv.Windows;

namespace Sarv.Proof.Whole;

using Pictures = Sarv.Proof.Island.Pictures;

/// <summary>
/// "Make the notes shorter" and a wish for all answers, in the whole app with the board beside the monitors. Nothing of the
/// screen is read, and nothing is spoken aloud.
/// </summary>
internal static partial class BoardChanges
{
    /// <param name="model">Null for prepared answers.</param>
    public static async Task<int> Run(string? connection, string? model)
    {
        if (connection is not null && (connection != ConnectionIds.ClaudeCode || model is null))
        {
            Console.WriteLine("Only claude-code can be asked here, with a model.");
            return 2;
        }

        OurPicture.ForgetCallingSession();
        var report = new Report();
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        var folder = Pictures.Folder(model is null ? "whole-shorter" : "whole-shorter-live");
        await BoardWhole.Prepare();
        using var app = new BoardWhole.App(BoardWhole.Png(monitor), model is null ? [] : [model]);
        BoardWhole.GetsReady(app, report);
        app.Ask("mute");

        if (!Ask("1-notes", "Explain this in depth."))
        {
            return 1;
        }

        var before = Blocks("1-notes");
        if (!Ask("2-shorter", "Make the notes shorter."))
        {
            return 1;
        }

        var after = Blocks("2-shorter");
        var changed = before.Keys.Where(id => after.TryGetValue(id, out var now) && now != before[id]).ToList();
        var (was, now) = (changed.Sum(id => Words(before[id])), changed.Sum(id => Words(after[id])));
        report.Check("in-place", changed.Count > 0 && before.Keys.SequenceEqual(after.Keys.Take(before.Count)),
            $"{changed.Count} of {before.Count} blocks are changed under their old names, {after.Count - before.Count} are new");
        report.Check("shorter", now < was, $"{was} words in the changed blocks before, {now} now; on the whole board {before.Values.Sum(Words)} before, {after.Values.Sum(Words)} now");

        if (!Ask("3-always", "I always want examples from cricket."))
        {
            return 1;
        }

        // It comes at a quiet moment, and those are looked for every 5 seconds.
        var isSaid = WholeRun.WaitUntil(() => app.Ask("shown") == "Notice", TimeSpan.FromSeconds(12));
        var saved = new SettingsFile(Path.Combine(BoardWhole.Folder, "private", "settings.json")).Current.Preferences;
        report.Check("remembered", saved.Count == 1 && isSaid, $"in the settings: {string.Join(" | ", saved)}; the island says so: {isSaid}");

        if (!Ask("4-next", "Why does this cell need a wall?"))
        {
            return 1;
        }

        // Only what is new. The answer before it is full of cricket, and the wish itself stands at the end of the file.
        var known = Blocks("3-always");
        string[] next = [
            .. File.ReadLines(Path.Combine(folder, "4-next.txt")).SkipWhile(l => l.Length > 0).Skip(1).TakeWhile(l => l.Length > 0).Reverse().TakeWhile(l => !l.StartsWith("Student: ", StringComparison.Ordinal)).Reverse(),
            .. Blocks("4-next").Where(b => !known.ContainsKey(b.Key)).Select(b => b.Value),
        ];
        Report.Info("next answer", $"words of cricket in it: {next.Sum(l => Cricket().Count(l))}. An example can do without them, so read it: {string.Join(" / ", next)}");
        app.Tell("quit");
        report.Check("quit", app.Process.WaitForExit(9000), "ends when told to");
        app.Complain();
        Report.Info("folder", folder);
        return report.ExitCode;

        bool Ask(string name, string question)
        {
            app.Ask($"ask {question}");
            var (_, ended) = app.Finish(name, TimeSpan.FromMinutes(5));
            if (ended != "Idle")
            {
                report.Check(name, false, $"ended as {ended}");
                return false;
            }

            app.Ask($"tell {Path.Combine(folder, name + ".txt")}");
            using var pictures = new WindowPicture(app.Board(), monitor);
            foreach (var page in new[] { 1, 2 })
            {
                app.Ask($"look {page}");
                Thread.Sleep(600);
                pictures.Take()?.Save(Path.Combine(folder, $"{name}-page-{page}.png"));
            }

            return true;
        }

        Dictionary<string, string> Blocks(string name) => File.ReadLines(Path.Combine(folder, name + ".txt")).TakeWhile(l => l.Length > 0)
            .ToDictionary(l => l[..l.IndexOf(' ')], l => l[(l.IndexOf(' ') + 1)..]);
    }

    /// <summary>Of a line of script, without its own words and the places in a drawing.</summary>
    private static int Words(string line) => Names().Replace(line, " ").Split([' ', '"', ',', '[', ']', '{', '}', ':'], StringSplitOptions.RemoveEmptyEntries)
        .Count(w => !double.TryParse(w, out _));

    [GeneratedRegex("\"[a-z]+\":")]
    private static partial Regex Names();

    [GeneratedRegex("cricket|batsman|batter|bowler|wicket|\\bbat\\b|stumps?", RegexOptions.IgnoreCase)]
    private static partial Regex Cricket();
}
