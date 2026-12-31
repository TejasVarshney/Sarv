using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Sarv.Core.Ai;
using Sarv.Core.Settings;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Settings;

/// <summary>Chooses the AI and its model, shows how each one is doing, keeps the key, and tests.</summary>
internal sealed partial class AiBlock : StackPanel
{
    private static readonly TimeSpan CheckLimit = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan TestLimit = TimeSpan.FromSeconds(60);

    private readonly SettingsLogic _settings;
    private readonly IAiChecks _checks;
    private readonly Action<string?> _tell;
    private readonly CancellationToken _left;
    private readonly Dictionary<string, TextBlock> _states = [];
    private readonly StackPanel _details = new() { Spacing = 24 };

    /// <param name="tell">Gets what went wrong with a change, or null.</param>
    /// <param name="left">The page is gone.</param>
    public AiBlock(SettingsLogic settings, IAiChecks checks, Action<string?> tell, CancellationToken left)
    {
        (_settings, _checks, _tell, _left) = (settings, checks, tell, left);
        Spacing = 24;
        var offers = settings.Offers;
        if (offers.Count == 0)
        {
            Children.Add(Build.Plain(Texts.Get(Text.NoAiYet)));
            return;
        }

        var choices = new List<(string, UIElement, string)>();
        foreach (var offer in offers)
        {
            var state = Build.Help(Texts.Get(Text.AiChecking));
            AutomationProperties.SetLiveSetting(state, AutomationLiveSetting.Polite);
            _states[offer.ConnectionId] = state;
            choices.Add((offer.ConnectionId, new StackPanel { Margin = new(0, 0, 0, 6), Children = { Build.Plain(offer.Name), state } }, offer.Name));
        }

        var name = Texts.Get(Text.WhichAi);
        Children.Add(Build.Field(name,
            Build.Choose(name, choices, settings.Chosen?.ConnectionId ?? "", id =>
            {
                _tell(_settings.ChooseAi(id));
                FillDetails();
            }),
            settings.Settings.Age == AgeBand.Adult ? null : Build.Help(Texts.Get(Text.WhichAiForAge)),
            Build.Press(Texts.Get(Text.CheckAgain), CheckAll)));
        Children.Add(_details);
        FillDetails();
        CheckAll();
    }

    private void FillDetails()
    {
        _details.Children.Clear();
        if (_settings.Chosen is not { } chosen)
        {
            return;
        }

        if (chosen.ConnectionId == ConnectionIds.Api)
        {
            _details.Children.Add(Provider());
            _details.Children.Add(Key());
            _details.Children.Add(ApiModel());
            _details.Children.Add(Test());
            return;
        }

        var model = Texts.Get(Text.Model);
        _details.Children.Add(Build.Field(model, Build.Pick(
            model, [.. chosen.Models.Select(m => (m.Id, m.Name))], _settings.Settings.Quick.Model, id => _tell(_settings.ChooseModel(id)))));
        _details.Children.Add(Test());
    }

    private StackPanel Provider()
    {
        var name = Texts.Get(Text.Provider);
        var now = _settings.Provider;
        var address = new TextBox { MinWidth = 280, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, Text = now.Address is null ? _settings.Settings.ApiAddress : "", PlaceholderText = "https://" };
        AutomationProperties.SetName(address, Texts.Get(Text.ApiAddress));
        var own = Build.Field(Texts.Get(Text.ApiAddress), address, Build.Press(Texts.Get(Text.UseAddress), () => Use(address.Text)));
        own.Visibility = now.Address is null ? Visibility.Visible : Visibility.Collapsed;
        return Build.Group(Build.Field(name, Build.Pick(name, [.. ApiAccess.Providers.Select(p => (p, p.Name))], now, chosen =>
        {
            own.Visibility = chosen.Address is null ? Visibility.Visible : Visibility.Collapsed;
            if (chosen.Address is { } known)
            {
                Use(known);
            }
        })), own);

        void Use(string typed)
        {
            var problem = _settings.ChooseAddress(typed);
            _tell(problem);
            if (problem is null)
            {
                FillDetails();
                Check(ConnectionIds.Api);
            }
        }
    }

    /// <summary>With the names that the provider gives, but any other can be typed.</summary>
    private StackPanel ApiModel()
    {
        var name = Texts.Get(Text.ModelBox);
        var box = new ComboBox { IsEditable = true, MinWidth = 280, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(box, name);
        box.Loaded += (_, _) => box.Text = _settings.Settings.Quick.Model;
        box.TextSubmitted += (_, e) => Choose(e.Text);
        box.SelectionChanged += (_, _) => Choose(box.SelectedItem as string);
        box.LostFocus += (_, _) => Choose(box.Text);
        Fill();
        return Build.Field(name, box, Build.Help(Texts.Get(Text.ModelHelp)));

        void Choose(string? model)
        {
            if (model?.Trim() is { Length: > 0 } wanted && wanted != _settings.Settings.Quick.Model)
            {
                _tell(_settings.ChooseModel(wanted));
            }
        }

        async void Fill()
        {
            using var ct = CancellationTokenSource.CreateLinkedTokenSource(_left);
            ct.CancelAfter(CheckLimit);
            try
            {
                foreach (var model in await Task.Run(() => _checks.ApiModelsAsync(ct.Token), ct.Token))
                {
                    box.Items.Add(model);
                }
            }
            catch (Exception e)
            {
                // The state beside the name of the AI says what is wrong.
                Trace.TraceWarning($"The models of the API are not known: {e.Message}");
            }
        }
    }

    private StackPanel Key()
    {
        var name = Texts.Get(Text.KeyBox);
        var box = new PasswordBox { MinWidth = 280, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, PasswordRevealMode = PasswordRevealMode.Hidden };
        AutomationProperties.SetName(box, name);
        var save = Build.Press(Texts.Get(Text.SaveKey), () =>
        {
            var problem = _settings.SaveKey(box.Password);
            _tell(problem);
            if (problem is null)
            {
                FillDetails();
                Check(ConnectionIds.Api);
            }
        });
        save.IsEnabled = false;
        box.PasswordChanged += (_, _) => save.IsEnabled = !string.IsNullOrWhiteSpace(box.Password);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { save } };
        if (_settings.HasKey)
        {
            buttons.Children.Add(Build.Press(Texts.Get(Text.RemoveKey), () =>
            {
                _tell(_settings.RemoveKey());
                FillDetails();
                Check(ConnectionIds.Api);
            }));
        }

        return Build.Field(name, box, buttons, Build.Help(Texts.Get(_settings.HasKey ? Text.KeyStored : Text.KeyHelp)));
    }

    private StackPanel Test()
    {
        var result = Build.Plain("");
        AutomationProperties.SetLiveSetting(result, AutomationLiveSetting.Polite);
        result.Visibility = Visibility.Collapsed;
        Button? button = null;
        button = Build.Press(Texts.Get(Text.TryTheAi), async () =>
        {
            button!.IsEnabled = false;
            (result.Text, result.Visibility) = (Texts.Get(Text.Trying), Visibility.Visible);
            var text = await Within(TestLimit, async ct => AiTexts.Test(await _checks.TestAsync(_settings.Settings.Quick, ct)), Text.TestFailed);
            if (!_left.IsCancellationRequested)
            {
                (result.Text, button.IsEnabled) = (text, true);
            }
        });
        return Build.Group(button, result, Build.Help(Texts.Get(Text.TryHelp)));
    }

    private void CheckAll()
    {
        foreach (var id in _states.Keys)
        {
            Check(id);
        }
    }

    private async void Check(string id)
    {
        _states[id].Text = Texts.Get(Text.AiChecking);
        var text = await Within(CheckLimit, async ct => AiTexts.State(id, await _checks.CheckAsync(id, ct)), Text.AiNotReachable);
        if (!_left.IsCancellationRequested)
        {
            _states[id].Text = text;
        }
    }

    /// <summary>Other programs and the internet are behind this, so it can take for ever or fail in any way.</summary>
    private async Task<string> Within(TimeSpan limit, Func<CancellationToken, Task<string>> ask, Text otherwise)
    {
        using var ct = CancellationTokenSource.CreateLinkedTokenSource(_left);
        ct.CancelAfter(limit);
        try
        {
            return await Task.Run(() => ask(ct.Token), ct.Token).WaitAsync(limit, _left);
        }
        catch (Exception e)
        {
            if (!_left.IsCancellationRequested)
            {
                Trace.TraceWarning($"Asking how an AI is doing failed: {e}");
            }

            return Texts.Get(otherwise, e is TimeoutException or OperationCanceledException ? Texts.Get(Text.TooSlow) : "").Trim();
        }
    }
}
