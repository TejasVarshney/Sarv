using Microsoft.UI.Xaml;
using Microsoft.Windows.ApplicationModel.Resources;
using Sarv.Shell.Island;
using Sarv.Shell.Logic;
using Sarv.Windows;

namespace Sarv.Shell;

public partial class App : Application
{
    private object? _running;

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var texts = new ResourceManager().MainResourceMap.GetSubtree("Resources");
        Texts.Source = name => texts.GetValue(name).ValueAsString;
        var words = Environment.GetCommandLineArgs().Skip(1).ToArray();
        if (words is ["--test-island", ..])
        {
            UnhandledException += (_, e) => Console.Error.WriteLine(e.Exception);
            _running = new TestIsland(new(Monitors.All().Single(m => m.IsPrimary), isCaptured: words.Contains("--visible-to-capture")));
            return;
        }

        var window = new MainWindow();
        _running = window;
        window.Activate();
    }
}
