using System.Diagnostics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Sarv.Core.Listening;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Settings;

/// <summary>Chooses the microphone. It is switched on only by the button, and goes off by itself.</summary>
internal sealed partial class MicrophoneBlock : StackPanel
{
    private static readonly TimeSpan OpenLimit = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan Look = TimeSpan.FromMilliseconds(33);

    private readonly SettingsLogic _settings;
    private readonly IMicrophone _microphone;
    private readonly LevelMeter _meter = new();
    private readonly ProgressBar _bar = new() { Maximum = 1, Height = 6, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _says = Build.Help("");
    private readonly Button _button;
    private readonly DispatcherQueueTimer _timer;
    private IRecording? _recording;
    private long _start;
    private bool _isOpening;

    public MicrophoneBlock(SettingsLogic settings, IMicrophone microphone, Action<string?> tell, CancellationToken left)
    {
        (_settings, _microphone) = (settings, microphone);
        Spacing = 8;
        var name = Texts.Get(Text.Microphone);
        IReadOnlyList<MicrophoneInfo> all;
        try
        {
            all = microphone.List();
        }
        catch (Exception e)
        {
            Trace.TraceWarning($"The microphones could not be listed: {e}");
            all = [];
        }

        Children.Add(Build.Head(name));
        Children.Add(Build.Pick<string?>(name, [(null, Texts.Get(Text.MicrophoneOfWindows)), .. all.Select(m => ((string?)m.Id, m.Name))],
            settings.Settings.MicrophoneId, id =>
            {
                Stop();
                tell(settings.Change(s => s with { MicrophoneId = id }));
            }));
        _button = Build.Press(Texts.Get(Text.MicrophoneTry), () =>
        {
            if (_recording is null)
            {
                Start(left);
            }
            else
            {
                Stop();
            }
        });
        AutomationProperties.SetName(_bar, Texts.Get(Text.MicrophoneLevel));
        AutomationProperties.SetLiveSetting(_says, AutomationLiveSetting.Polite);
        _bar.Visibility = _says.Visibility = Visibility.Collapsed;
        Children.Add(_button);
        Children.Add(_bar);
        Children.Add(_says);
        Children.Add(Build.Help(Texts.Get(Text.MicrophoneHelp)));
        Children.Add(new HyperlinkButton { Content = Texts.Get(Text.OpenMicrophonePage), NavigateUri = new("ms-settings:privacy-microphone"), Padding = new(0) });
        _timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _timer.Interval = Look;
        _timer.Tick += (_, _) => Safely.Do(() =>
        {
            _meter.Step(Look);
            _bar.Value = _meter.Level;
            if (Stopwatch.GetElapsedTime(_start) > Longest)
            {
                Stop();
            }
        });
        left.Register(Stop);
    }

    private async void Start(CancellationToken left)
    {
        if (_isOpening)
        {
            return;
        }

        (_isOpening, _button.IsEnabled) = (true, false);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(left);
        limit.CancelAfter(OpenLimit);
        var opening = Task.Run(() => _microphone.StartAsync(_settings.Settings.MicrophoneId, limit.Token));
        try
        {
            var recording = await opening.WaitAsync(OpenLimit, left);
            recording.Level += _meter.Hear;
            (_recording, _start) = (recording, Stopwatch.GetTimestamp());
            _button.Content = Texts.Get(Text.MicrophoneStop);
            Say(Texts.Get(Text.MicrophoneSay));
            _bar.Visibility = Visibility.Visible;
            _timer.Start();
        }
        catch (Exception e)
        {
            // A driver that opens too late must not leave the microphone on.
            _ = opening.ContinueWith(late => Close(late.Result), TaskContinuationOptions.OnlyOnRanToCompletion);
            Trace.TraceWarning($"The microphone could not be tried: {e}");
            Say(Texts.Get((e as MicrophoneUnavailableException)?.Problem switch
            {
                MicrophoneProblem.BlockedByWindows => Text.MicrophoneBlocked,
                MicrophoneProblem.InUse => Text.MicrophoneInUse,
                _ => Text.NoMicrophone,
            }));
        }
        finally
        {
            (_isOpening, _button.IsEnabled) = (false, true);
        }

        if (left.IsCancellationRequested)
        {
            Stop();
        }
    }

    private void Stop()
    {
        _timer.Stop();
        if (_recording is { } recording)
        {
            _recording = null;
            recording.Level -= _meter.Hear;
            Close(recording);
            _button.Content = Texts.Get(Text.MicrophoneTry);
            _bar.Visibility = _says.Visibility = Visibility.Collapsed;
        }
    }

    private void Say(string text) => (_says.Text, _says.Visibility) = (text, Visibility.Visible);

    private static async void Close(IRecording recording)
    {
        try
        {
            await Task.Run(async () => await recording.DisposeAsync());
        }
        catch (Exception e)
        {
            Trace.TraceError($"The microphone could not be turned off: {e}");
        }
    }
}
