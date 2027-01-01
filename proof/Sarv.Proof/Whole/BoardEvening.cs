using System.Globalization;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Settings;
using Sarv.Proof.Boards;
using Sarv.Windows;

namespace Sarv.Proof.Whole;

using Pictures = Sarv.Proof.Island.Pictures;

/// <summary>
/// Many questions on one board, in the whole app with the board beside the monitors. Nothing of the screen is read, and
/// nothing is spoken aloud.
/// </summary>
internal static class BoardEvening
{
    private const int Questions = 15;
    private const string OtherWish = "short notes, please";

    /// <summary>With prepared answers: what it costs.</summary>
    public static async Task<int> Long()
    {
        var report = new Report();
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        var folder = Pictures.Folder("whole-long");
        await BoardWhole.Prepare();
        using var app = new BoardWhole.App(BoardWhole.Png(monitor));
        BoardWhole.GetsReady(app, report);
        app.Ask("mute");
        var (after5, peak) = (0L, 0L);
        List<double> early = [], late = [];
        for (var i = 1; i <= Questions; i++)
        {
            app.Ask("frames");
            app.Ask($"ask Question {i}: how do cells live?");
            var (_, ended) = app.Finish($"{i}", TimeSpan.FromMinutes(1));
            if (ended != "Idle")
            {
                report.Check($"question {i}", false, $"ended as {ended}");
                return 1;
            }

            (i <= 5 ? early : late).AddRange(app.Ask("frames").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(g => double.Parse(g, CultureInfo.InvariantCulture)));

            // The board is written to its file two seconds later.
            Thread.Sleep(2500);
            var memory = app.Memory;
            peak = Math.Max(peak, memory);
            after5 = i == 5 ? memory : after5;
            Report.Info($"after {i}", $"{memory / 1e6:F0} MB, board: {app.Ask("board")} (open, blocks, lines of talk)");
        }

        var more = (app.Memory - after5) / 1e6;
        report.Check("memory", more <= 50, $"{after5 / 1e6:F0} MB after question 5, {app.Memory / 1e6:F0} after question {Questions} ({more:+0;-0} MB, goal 50), {peak / 1e6:F0} at most");
        report.Check("frames", At95(late) <= 17.5, $"95% of the gaps between frames within {At95(early):F1} ms in questions 1 to 5 and {At95(late):F1} after them, longest {early.Max():F1} and {late.Max():F1}, goal 17.5; {early.Count + late.Count} frames");
        Look(app, monitor, folder, "end", [1, 4]);
        var blocks = app.Ask("board").Split(' ')[1];
        app.Tell("quit");
        var quits = app.Process.WaitForExit(9000);
        var file = Directory.GetFiles(Path.Combine(BoardWhole.Folder, "saved", "Boards"), "*" + BoardFile.Extension).Single();
        report.Check("file", quits && $"{BoardWhole.Kept().Single().Blocks.Count}" == blocks, $"{new FileInfo(file).Length / 1e3:F0} KB with all {blocks} blocks, which are the same four again and again");
        app.Complain();
        Report.Info("folder", folder);
        return report.ExitCode;
    }

    /// <summary>Five questions, as in a lesson. Only one other wish is kept for the first three of them.</summary>
    /// <param name="model">Null for prepared answers.</param>
    public static async Task<int> Lesson(string? connection, string? model)
    {
        if (connection is not null && (connection != ConnectionIds.ClaudeCode || model is null))
        {
            Console.WriteLine("Only claude-code can be asked here, with a model.");
            return 2;
        }

        OurPicture.ForgetCallingSession();
        var report = new Report();
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        var folder = Pictures.Folder(model is null ? "whole-lesson" : "whole-lesson-live");
        await BoardWhole.Prepare();
        using var app = new BoardWhole.App(BoardWhole.Png(monitor), model is null ? [] : [model]);
        BoardWhole.GetsReady(app, report);
        app.Ask("mute");
        app.Ask($"wish {OtherWish}");
        string[] questions = [
            "Explain this in depth.", "Why does this cell need a wall?", "Make the notes shorter.", "I always want examples from cricket.",
            "What is Newton's second law?"];
        var talked = 0;
        foreach (var (i, question) in questions.Index())
        {
            app.Ask($"ask {question}");
            var (times, ended) = app.Finish($"{i + 1} {question}", TimeSpan.FromMinutes(5));
            if (ended != "Idle")
            {
                // Also at a usage limit: nothing more is asked.
                report.Check($"question {i + 1}", false, $"ended as {ended}");
                return 1;
            }

            var file = Path.Combine(folder, $"{i + 1}.txt");
            app.Ask($"tell {file}");
            string[] talk = [.. File.ReadLines(file).SkipWhile(l => l.Length > 0).Skip(1).TakeWhile(l => l.Length > 0)];
            var first = talk.Skip(talked).FirstOrDefault(l => l.StartsWith("AI: ", StringComparison.Ordinal))?[4..] ?? "";
            talked = talk.Length;
            var words = first.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            report.Check($"first words {i + 1}", words is > 0 and <= 8, $"{words}, goal 8: \"{first}\"; first line of the answer after {First("line-Say") / 1000:F1} s, first writing after {First("ink") / 1000:F1} s");
            Look(app, monitor, folder, $"{i + 1}", [1, 2, 3, 4]);

            double First(string name) => BoardWhole.At(times, name).FirstOrDefault(double.NaN);
        }

        var all = File.ReadAllText(Path.Combine(folder, "3.txt"));
        report.Check("no theme", !all.Contains("cricket", StringComparison.OrdinalIgnoreCase), $"cricket in the first three answers, when only \"{OtherWish}\" was kept: {all.Contains("cricket", StringComparison.OrdinalIgnoreCase)}");
        Report.Info("wishes", string.Join(" | ", new SettingsFile(Path.Combine(BoardWhole.Folder, "private", "settings.json")).Current.Preferences));
        app.Tell("quit");
        report.Check("quit", app.Process.WaitForExit(9000), "ends when told to");
        foreach (var file in Directory.GetFiles(Path.Combine(BoardWhole.Folder, "saved", "Boards")))
        {
            Report.Info("file", $"{new FileInfo(file).Length / 1e3:F0} KB");
        }

        app.Complain();
        Report.Info("folder", folder);
        return report.ExitCode;
    }

    private static void Look(BoardWhole.App app, MonitorInfo monitor, string folder, string name, int[] pages)
    {
        using var pictures = new WindowPicture(app.Board(), monitor);
        foreach (var page in pages)
        {
            app.Ask($"look {page}");
            Thread.Sleep(600);
            pictures.Take()?.Save(Path.Combine(folder, $"{name}-page-{page}.png"));
        }
    }

    private static double At95(List<double> gaps) => gaps.Count == 0 ? double.NaN : gaps.Order().ElementAt((int)(gaps.Count * 0.95));
}
