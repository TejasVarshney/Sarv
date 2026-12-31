using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Settings;

/// <summary>Offers the download that understanding speech needs. It is not there when nothing is missing, and downloads only after a click.</summary>
internal sealed partial class SpeechBlock : StackPanel
{
    private readonly SettingsLogic _settings;
    private readonly SpeechFiles _files;
    private readonly TextBlock _needed = Build.Plain("");
    private readonly ProgressBar _bar = new() { Maximum = 1, Height = 6, Width = 380, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _says = Build.Help("");
    private readonly TextBlock _problem = Build.Plain("");
    private readonly Button _button;

    public SpeechBlock(SettingsLogic settings, SpeechFiles files, CancellationToken left)
    {
        (_settings, _files) = (settings, files);
        Spacing = 8;
        _button = Build.Press("", () => _ = files.Now is null ? files.GetAsync(settings.Settings.SpeechModel) : files.StopAsync());
        AutomationProperties.SetName(_bar, Texts.Get(Text.SpeechModelChoice));
        AutomationProperties.SetLiveSetting(_problem, AutomationLiveSetting.Polite);
        foreach (var part in new UIElement[] { _needed, _problem, _bar, _says, _button })
        {
            Children.Add(part);
        }

        var thread = DispatcherQueue;
        void OnChanged() => thread.Queue(Follow);
        files.Changed += OnChanged;
        left.Register(() => files.Changed -= OnChanged);
        Follow();
    }

    /// <summary>Call it when another model was chosen.</summary>
    public void Follow()
    {
        var model = _settings.Settings.SpeechModel;
        var size = SpeechFiles.About(model).Megabytes;
        var now = _files.Now;
        Visibility = Show(now is not null || _files.Find(model) is null);
        _needed.Text = Texts.Get(Text.DownloadNeeded, size);
        _problem.Text = _files.Problem ?? "";
        _says.Text = Texts.Get(Text.Downloading, (int)((now?.Share ?? 0) * 100));
        _bar.Value = now?.Share ?? 0;
        _button.Content = now is null ? Texts.Get(Text.Download, size) : Texts.Get(Text.DownloadStop);
        _needed.Visibility = Show(now is null);
        _problem.Visibility = Show(now is null && _files.Problem is not null);
        _bar.Visibility = _says.Visibility = Show(now is not null);
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}
