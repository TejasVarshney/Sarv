using Sarv.Core.Settings;

namespace Sarv.Shell;

/// <summary>Orders for the whole app from the proof program. Works only with --obey, which students do not type.</summary>
internal static class TestApp
{
    public static string Obey(SarvApp app, ISettingsStore settings, string order)
    {
        switch (order)
        {
            case "windows":
                // The island's window, the icon's, and the one that is open.
                return string.Join(' ', app.Island.Window.Handle, app.Icon.Handle, Window(app));
            case "shown":
                return $"{app.Island.View?.Kind}";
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

    private static nint Window(SarvApp app) => app.OpenWindow is { } window ? WinRT.Interop.WindowNative.GetWindowHandle(window) : 0;
}
