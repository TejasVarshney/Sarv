using Sarv.Core.Settings;
using Sarv.Shell.Logic;

namespace Sarv.Shell;

/// <summary>Orders for the whole app from the proof program. Works only with --obey, and never with the student's own folders.</summary>
internal static class TestApp
{
    private static string _heard = "";

    public static string Obey(SarvApp app, ISettingsStore settings, string order)
    {
        switch (order)
        {
            case var _ when order.StartsWith("ask ", StringComparison.Ordinal):
                app.Teacher.Ask(order[4..]);
                break;
            case var _ when order.StartsWith("hear ", StringComparison.Ordinal):
                Hear(app, order[5..]);
                break;
            case "heard":
                return _heard;
            case "teacher":
                return $"{app.Teacher.View.State} {app.Teacher.View.Problem}".Trim();
            case "windows":
                // The island's window, the icon's, and the one that is open.
                return string.Join(' ', app.Island.Window.Handle, app.Icon.Handle, Window(app));
            case "shown":
                return $"{app.Island.View?.Kind}";
            case "press-board":
                app.Island.OnPressed(IslandAction.Board);
                break;
            case "press-boards":
                app.Island.OnPressed(IslandAction.Boards);
                break;
            case "paused":
                return $"{app.Icon.IsPaused}";
            case "settings":
                return $"{settings.Current.Age} {settings.Current.StartWithWindows}";
            case "start-with-windows":
                settings.Save(settings.Current with { StartWithWindows = !settings.Current.StartWithWindows });
                break;
            case "ready":
                return $"{app.IsReady}";
            case "delete-everything":
                app.DeleteEverything();
                break;
            case "save":
                app.Save();
                break;
            case "pause":
                app.Icon.Pause(!app.Icon.IsPaused);
                break;
            case "fault":
                app.Island.Window.DispatcherQueue.Queue(() => throw new InvalidOperationException("Why do volcanoes erupt"));
                break;
            case "quit":
                app.Quit();
                break;
            default:
                return $"unknown: {order}";
        }

        return "done";
    }

    /// <summary>Reads a sound file of 16-bit samples, one channel, 16,000 a second, as it reads what the microphone gives.</summary>
    private static async void Hear(SarvApp app, string file)
    {
        try
        {
            const int header = 44;
            var bytes = File.ReadAllBytes(file);
            var samples = new float[(bytes.Length - header) / 2];
            for (var i = 0; i < samples.Length; i++)
            {
                samples[i] = BitConverter.ToInt16(bytes, header + (i * 2)) / 32768f;
            }

            await app.Recognizer.WarmUpAsync(default);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var text = await Task.Run(() => app.Recognizer.TranscribeAsync(samples, default));
            _heard = $"{clock.ElapsedMilliseconds} {text}";
        }
        catch (Exception e)
        {
            _heard = $"0 {e.GetType().Name}";
        }
    }

    private static nint Window(SarvApp app) => app.OpenWindow is { } window ? WinRT.Interop.WindowNative.GetWindowHandle(window) : 0;
}
