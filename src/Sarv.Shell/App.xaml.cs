using System.Diagnostics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.ApplicationModel.Resources;
using Sarv.Core.Settings;
using Sarv.Shell.Island;
using Sarv.Shell.Logic;
using Sarv.Windows;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Shell;

public partial class App : Application
{
    private readonly List<object> _running = [];

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var texts = new ResourceManager().MainResourceMap.GetSubtree("Resources");
        Texts.Source = name => texts.GetValue(name).ValueAsString;
        var words = Environment.GetCommandLineArgs().Skip(1).ToArray();
        if (words.Contains("--obey") || words is ["--test-island", ..])
        {
            UnhandledException += (_, e) => Console.Error.WriteLine(e.Exception);
            Trace.Listeners.Add(new TextWriterTraceListener(Console.Error));
        }

        // Only the test modes know this switch.
        OutOfPictures.IsOff = words is ["--test-windows" or "--test-island", ..] && words.Contains("--visible-to-capture");
        OutOfPictures.WatchThisThread();
        switch (words)
        {
            case ["--test-island", ..]:
                _running.Add(new TestIsland(new(Monitors.All().Single(m => m.IsPrimary))));
                break;
            case ["--test-windows", ..]:
                _running.Add(new TestWindows());
                break;
            case ["--demo", ..]:
                _running.Add(new Demo(words.Contains("--obey")));
                break;
            default:
                // Another folder is for checks, so that they never touch what the student has.
                StartForStudent(words is ["--folder", var folder, ..]
                    ? new(Path.Combine(folder, "private"), Path.Combine(folder, "saved"))
                    : SarvFolders.Real, words.Contains("--obey"));
                break;
        }
    }

    private void StartForStudent(SarvFolders folders, bool obeys)
    {
        var thread = DispatcherQueue.GetForCurrentThread();
        SarvApp? app = null;
        var log = new AppLog(folders.Log, TimeProvider.System);
        if (SingleCopy.Take(folders.Private, () => thread.Queue(() =>
            {
                log.Note(LogNote.AskedToOpenByAnotherCopy);
                app?.Open();
            })) is not { } single)
        {
            Exit();
            return;
        }

        Trace.Listeners.Add(log);
        UnhandledException += (_, e) =>
        {
            // A fault in one button should not take the island away from the student.
            log.Fault(e.Exception);
            e.Handled = true;
        };
        log.Note(LogNote.Started);
        if (Load(folders, log) is not { } settings)
        {
            log.Note(LogNote.Quit);
            Exit();
            return;
        }

        try
        {
            app = new(Parts.StandIns(settings), folders, log, new RealDesktop());
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Without this it would run on unseen, and every later start would only call this one.
            log.Fault(e);
            single.Dispose();
            PInvoke.MessageBox(default, Texts.Get(Text.CannotStart), Texts.Get(Text.TrayName), MESSAGEBOX_STYLE.MB_ICONERROR | MESSAGEBOX_STYLE.MB_SETFOREGROUND);
            Exit();
            return;
        }

        app.IsQuitting += single.Dispose;
        _running.AddRange([single, app]);
        app.GoOnWithFirstStart();
        if (obeys)
        {
            Orders.Obey(thread, order => TestApp.Obey(app, settings, order));
        }
    }

    /// <summary>Never starts with default settings when there are others that cannot be read now: the next change would overwrite them.</summary>
    /// <returns>Null when the student gave up.</returns>
    private static SettingsFile? Load(SarvFolders folders, AppLog log)
    {
        while (true)
        {
            try
            {
                return new(folders.Settings);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                log.Note(LogNote.SettingsAreHeld);
                if (PInvoke.MessageBox(default, Texts.Get(Text.SettingsHeld), Texts.Get(Text.SettingsHeldTitle),
                    MESSAGEBOX_STYLE.MB_RETRYCANCEL | MESSAGEBOX_STYLE.MB_ICONWARNING | MESSAGEBOX_STYLE.MB_SETFOREGROUND) != MESSAGEBOX_RESULT.IDRETRY)
                {
                    return null;
                }
            }
        }
    }
}
