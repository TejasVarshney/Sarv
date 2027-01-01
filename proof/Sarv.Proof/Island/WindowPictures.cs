using System.Globalization;
using Sarv.Windows;

namespace Sarv.Proof.Island;

/// <summary>Pictures of the settings and the first start, for a person to look at.</summary>
internal static class WindowPictures
{
    private static readonly (string Name, string[] Orders)[] All =
    [
        ("settings-ai", ["page Ai"]),
        ("settings-ai-api", ["age Under13", "page Ai"]),
        ("settings-ai-key", ["key", "page Ai"]),
        ("settings-ai-key-end", ["end"]),
        ("settings-ai-board", ["age Adult", "deep claude-code", "page Ai"]),
        ("settings-ai-board-end", ["end"]),
        ("settings-ai-board-api", ["deep api", "page Ai"]),
        ("settings-ai-board-api-end", ["end"]),
        ("settings-ai-board-both-api", ["age Under13", "page Ai"]),
        ("settings-ai-board-both-api-end", ["end"]),
        ("settings-learning", ["age Adult", "page Learning"]),
        ("settings-learning-wishes", ["prefer I always want examples from cricket", "prefer हमेशा छोटे नोट्स", "prefer Every formula with its units written out in full, and one line in simple words about what each letter in it stands for", "end"]),
        ("settings-voice", ["page Voice"]),
        ("settings-voice-no-hindi", ["no-hindi", "page Voice"]),
        ("settings-voice-end", ["end"]),
        ("settings-voice-download", ["page Voice", "download"]),
        ("settings-voice-download-stopped", ["stop-download"]),
        ("settings-shortcut", ["page Shortcut"]),
        ("settings-look", ["pen #1F86E0", "page Look"]),
        ("settings-privacy", ["page Privacy"]),
        ("settings-privacy-end", ["end"]),
        ("settings-privacy-delete", ["ask-to-delete"]),
        ("first-1-who", ["pen #FF3B6B", "age NotAsked", "card Who"]),
        ("first-1-who-child", ["age Under13", "card Who"]),
        ("first-2-level", ["age Adult", "card Level"]),
        ("first-3-ai", ["card Ai"]),
        ("first-4-microphone", ["card Microphone"]),
        ("first-5-keys", ["card Shortcut"]),
        ("first-5-keys-held", ["hold"]),
        ("first-6-ready", ["card Ready"]),
    ];

    public static int Run()
    {
        var report = new Report();
        var monitor = Monitors.All().Single(m => m.IsPrimary);
        var folder = Pictures.Folder("windows");
        foreach (var theme in new[] { "light", "dark" })
        {
            using var back = new BackWindow.Remote();
            using var app = new RemoteWindows();
            Thread.Sleep(300);
            app.Ask($"theme {theme}");
            var window = (nint)0;
            foreach (var (name, orders) in All)
            {
                foreach (var order in orders)
                {
                    if (app.Ask(order) is var answer && nint.TryParse(answer, CultureInfo.InvariantCulture, out var opened))
                    {
                        window = opened;
                    }
                }

                // The window comes up with a movement of Windows' own.
                Thread.Sleep(550);
                var isSaved = Pictures.SaveWindow(Path.Combine(folder, $"{theme}-{name}.png"), back.Handle, window, monitor);
                if (!isSaved)
                {
                    Thread.Sleep(4000);
                    isSaved = Pictures.SaveWindow(Path.Combine(folder, $"{theme}-{name}.png"), back.Handle, window, monitor);
                }

                report.Check($"{theme} {name}", isSaved, isSaved ? "saved" : "it was not in front, or another window was in the way");
            }
        }

        KeepsTypedKey(report);
        Report.Info("folder", folder);
        return report.ExitCode;
    }

    /// <summary>A key that is pasted but not saved stays there when the student chooses something else on the page.</summary>
    private static void KeepsTypedKey(Report report)
    {
        const string forScreen = "choose AI that answers your questions: ", forBoard = "choose For the blackboard: ", typed = "only-a-test";
        using var app = new RemoteWindows();
        Tell("page Ai");

        // The box stands above, and then below.
        Check("key-above", [$"{forScreen}Your own API"], $"{forBoard}Claude Code");
        Check("key-below", [$"{forScreen}Claude Code", $"{forBoard}Your own API"], $"{forScreen}Codex");

        void Check(string name, string[] before, string then)
        {
            foreach (var order in before)
            {
                Tell(order);
            }

            Tell($"type-key {typed}");
            Tell(then);
            var stays = app.Ask("typed-key") == typed;
            report.Check(name, stays, $"a key that is not saved yet stays when another AI is chosen in the other list: {stays}");
        }

        void Tell(string order)
        {
            app.Ask(order);

            // What is new on the page can be found once it has its place.
            Thread.Sleep(300);
        }
    }

    private sealed class RemoteWindows : RemoteSarv
    {
        public RemoteWindows()
            : base("--test-windows", "--obey", "--visible-to-capture") => Answer();
    }
}
