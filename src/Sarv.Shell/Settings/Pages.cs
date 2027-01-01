using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Sarv.Core.Listening;
using Sarv.Core.Settings;
using Sarv.Core.Speaking;
using Sarv.Shell.Island;
using Sarv.Shell.Logic;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Sarv.Shell.Settings;

/// <summary>What stands on the pages of the settings. The first start shows some of the same.</summary>
internal sealed class Pages(SettingsLogic settings, Parts parts)
{
    private CancellationTokenSource _left = new();

    /// <summary>Gets what went wrong with a change, or null when it went well.</summary>
    public Action<string?> Tell { get; set; } = _ => { };

    /// <summary>Ends what still uses or remembers things, before everything is deleted: with true, also the saved drawings and boards.</summary>
    public Func<bool, Task> LetGo { get; set; } = _ => Task.CompletedTask;

    /// <summary>The student deleted everything Sarv had stored. False when something could not be deleted.</summary>
    public event Action<bool>? Emptied;

    /// <summary>The page on show goes away: whatever it still does ends.</summary>
    public void Leave()
    {
        _left.Cancel();
        _left.Dispose();
        _left = new();
    }

    public static string NameOf(TalkShortcut shortcut) => Texts.Get(shortcut switch
    {
        TalkShortcut.CtrlShift => Text.CtrlShift,
        TalkShortcut.CtrlWin => Text.CtrlWin,
        _ => Text.CtrlAlt,
    });

    /// <param name="withBoard">The first start asks only for one AI, which then answers everywhere.</param>
    public UIElement[] Ai(bool withBoard) => [new AiBlock(settings, parts.Checks, withBoard, Tell, _left.Token)];

    public UIElement[] Learning() => AgeRules.IsAsked ? [Who(), Level(), Language(), Preferences()] : [Level(), Language(), Preferences()];

    public UIElement[] Voice() => [Microphone(), Hearing(), .. Speaking()];

    public UIElement[] Shortcut() => [HoldToTalk(), Build.Field(Texts.Get(Text.CopilotKey), Build.Help(Texts.Get(Text.CopilotKeyLater))), StartWithWindows()];

    public UIElement[] Look() => [Pen(), LightBoard()];

    /// <param name="isTitled">The page asks it already.</param>
    public UIElement Who(bool isTitled = false)
    {
        var name = Texts.Get(Text.WhoUsesIt);
        var adult = Build.Plain(Texts.Get(Text.AdultShouldSetUp));
        void Follow() => adult.Visibility = settings.Settings.Age is AgeBand.Under13 or AgeBand.From13To17 ? Visibility.Visible : Visibility.Collapsed;
        Follow();
        return Build.Group(isTitled ? null : Build.Head(name), Build.Choose(name,
            [
                (AgeBand.Under13, Texts.Get(Text.Under13)),
                (AgeBand.From13To17, Texts.Get(Text.From13To17)),
                (AgeBand.Adult, Texts.Get(Text.Adult)),
            ], settings.Settings.Age, age =>
            {
                Tell(settings.SetAge(age));
                Follow();
            }), adult, Build.Help(Texts.Get(Text.WhoHelp)));
    }

    public UIElement Level()
    {
        var name = Texts.Get(Text.WhichLevel);
        return Build.Field(name, Build.Pick(name, [.. Enum.GetValues<Level>().Select(l => (l, l switch
        {
            Core.Settings.Level.College => Texts.Get(Text.College),
            Core.Settings.Level.PhD => Texts.Get(Text.PhD),
            _ => Texts.Get(Text.Grade, (int)l + 1),
        }))], settings.Settings.Level, level => Save(s => s with { Level = level })), Build.Help(Texts.Get(Text.LevelHelp)));
    }

    public UIElement Language()
    {
        var name = Texts.Get(Text.WhichLanguage);
        return Build.Field(name, Build.Choose(name,
            [
                (AnswerLanguage.AsAsked, Texts.Get(Text.LanguageAsAsked)),
                (AnswerLanguage.English, Texts.Get(Text.LanguageEnglish)),
                (AnswerLanguage.Hindi, Texts.Get(Text.LanguageHindi)),
            ], settings.Settings.Language, language => Save(s => s with { Language = language })));
    }

    /// <summary>What the student said they always want. The AI can add to it while the page is there.</summary>
    private StackPanel Preferences()
    {
        var all = new StackPanel { Spacing = 4 };
        void Fill()
        {
            all.Children.Clear();
            foreach (var wish in settings.Settings.Preferences)
            {
                var remove = Build.Press(Texts.Get(Text.RemovePreference), () =>
                {
                    Tell(settings.RemovePreference(wish));
                });
                AutomationProperties.SetName(remove, $"{Texts.Get(Text.RemovePreference)}: {wish}");
                var text = Build.Plain(wish);
                text.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(remove, 1);
                all.Children.Add(new Grid
                {
                    ColumnSpacing = 16, ColumnDefinitions = { new(), new() { Width = GridLength.Auto } }, Children = { text, remove },
                });
            }

            if (all.Children.Count == 0)
            {
                all.Children.Add(Build.Plain(Texts.Get(Text.PreferencesNone)));
            }
        }

        var shown = settings.Settings.Preferences;
        void Follow(SarvSettings news) => all.DispatcherQueue.Queue(() =>
        {
            if (!Equals(shown, settings.Settings.Preferences))
            {
                shown = settings.Settings.Preferences;
                Fill();
            }
        });
        parts.Settings.Changed += Follow;
        _left.Token.Register(() => parts.Settings.Changed -= Follow);
        Fill();
        return Build.Field(Texts.Get(Text.Preferences), all, Build.Help(Texts.Get(Text.PreferencesHelp)));
    }

    private StackPanel LightBoard()
    {
        var name = Texts.Get(Text.LightBoard);
        return Build.Field(name, Build.Switch(name, settings.Settings.LightBoard, on => Save(s => s with { LightBoard = on })), Build.Help(Texts.Get(Text.LightBoardHelp)));
    }

    private StackPanel PicturesForBoard()
    {
        var name = Texts.Get(Text.PicturesForBoard);
        return Build.Field(name, Build.Switch(name, settings.Settings.Pictures, on => Save(s => s with { Pictures = on })), Build.Help(Texts.Get(Text.PicturesForBoardHelp)));
    }

    public UIElement Microphone() => new MicrophoneBlock(settings, parts.Microphone, Tell, _left.Token);

    /// <summary>Only there when a file for understanding speech is missing.</summary>
    private SpeechBlock Speech() => new(settings, parts.Speech, _left.Token);

    public UIElement HoldToTalk(Action? changed = null)
    {
        var name = Texts.Get(Text.HoldToTalk);
        return Build.Field(name, Build.Choose(name, [.. Enum.GetValues<TalkShortcut>().Select(s => (s, NameOf(s)))], settings.Settings.Shortcut, shortcut =>
        {
            Save(s => s with { Shortcut = shortcut });
            changed?.Invoke();
        }), Build.Help(Texts.Get(Text.HoldToTalkHelp)));
    }

    public UIElement StartWithWindows()
    {
        var name = Texts.Get(Text.StartWithWindows);
        return Build.Field(name, Build.Switch(name, settings.Settings.StartWithWindows, on => Save(s => s with { StartWithWindows = on })));
    }

    /// <param name="page">For the second question.</param>
    public UIElement[] Privacy(Func<FrameworkElement> page) =>
    [
        Build.Field(Texts.Get(Text.WhatIsSentTitle), Build.Plain(settings.WhatIsSent)),
        PicturesForBoard(),
        Build.Field(Texts.Get(Text.SavedFiles),
            Build.Plain(Texts.Get(Text.SavedFilesHelp, settings.Folders.Saved)),
            Build.Press(Texts.Get(Text.OpenFolder), () =>
            {
                System.IO.Directory.CreateDirectory(settings.Folders.Saved);
                Build.Open(settings.Folders.Saved);
            })),
        Build.Field(Texts.Get(Text.DeleteAll),
            Build.Plain(Texts.Get(Text.DeleteAllHelp)),
            Build.Press(Texts.Get(Text.DeleteAll) + "…", () => _ = AskToDeleteAsync(page()))),
    ];

    public async Task AskToDeleteAsync(FrameworkElement on)
    {
        var drawings = settings.SavedDrawings;
        var too = new CheckBox { Content = Texts.Get(Text.DeleteDrawingsToo, drawings) };
        var question = new StackPanel { Spacing = 12, Children = { Build.Plain(Texts.Get(Text.DeleteAllHelp)), Build.Plain(Texts.Get(Text.DeleteAllAskHelp)) } };
        if (drawings > 0)
        {
            question.Children.Add(too);
        }

        var dialog = new ContentDialog
        {
            XamlRoot = on.XamlRoot, RequestedTheme = on.ActualTheme, Title = Texts.Get(Text.DeleteAllAsk), Content = question,
            PrimaryButtonText = Texts.Get(Text.DeleteNow), CloseButtonText = Texts.Get(Text.Cancel), DefaultButton = ContentDialogButton.Close,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await DeleteAsync(too.IsChecked == true);
        }
    }

    /// <summary>What follows when the student said yes.</summary>
    public async Task DeleteAsync(bool drawingsToo)
    {
        await LetGo(drawingsToo);
        IReadOnlyList<string> left = [];
        if (drawingsToo)
        {
            await parts.ForgetBoards(Delete);
        }
        else
        {
            Delete();
        }

        Emptied?.Invoke(left.Count == 0);
        if (left.Count > 0)
        {
            Tell(Texts.Get(Text.NotDeleted, string.Join(", ", left)));
        }

        void Delete() => left = settings.DeleteEverything(drawingsToo);
    }

    /// <summary>Which speech model, and getting it.</summary>
    public StackPanel Hearing()
    {
        var name = Texts.Get(Text.SpeechModelChoice);
        var speech = Speech();
        return Build.Field(name, Build.Choose(name,
            [(SpeechModel.Exact, Texts.Get(Text.SpeechExact)), (SpeechModel.Fast, Texts.Get(Text.SpeechFast))],
            settings.Settings.SpeechModel, model =>
            {
                Save(s => s with { SpeechModel = model });
                speech.Follow();
            }), speech);
    }

    private IEnumerable<UIElement> Speaking()
    {
        var voices = parts.Speaker.Voices;
        var now = settings.Settings.Speaking;
        yield return Voices(Text.EnglishVoice, "en", now.EnglishVoiceId, (s, id) => s with { EnglishVoiceId = id });
        yield return voices.Any(v => IsFor(v, "hi"))
            ? Voices(Text.HindiVoice, "hi", now.HindiVoiceId, (s, id) => s with { HindiVoiceId = id })
            : Build.Field(Texts.Get(Text.HindiVoice), Build.Plain(Texts.Get(Text.NoHindiVoice)),
                Build.Press(Texts.Get(Text.OpenSpeechPage), () => Build.Open("ms-settings:speech")));

        var speed = Texts.Get(Text.Speed);
        var slider = new Slider { Minimum = 0.5, Maximum = 2, StepFrequency = 0.1, TickFrequency = 0.5, Value = now.Speed, MaxWidth = 280, HorizontalAlignment = HorizontalAlignment.Left, Width = 280 };
        slider.TickPlacement = Microsoft.UI.Xaml.Controls.Primitives.TickPlacement.BottomRight;
        AutomationProperties.SetName(slider, speed);
        slider.ValueChanged += (_, e) => Save(s => s with { Speaking = s.Speaking with { Speed = Math.Round(e.NewValue, 1) } });
        yield return Build.Field(speed, slider);

        var (mute, captions) = (Texts.Get(Text.Mute), Texts.Get(Text.Captions));
        yield return Build.Field(mute, Build.Switch(mute, settings.Settings.Muted, on => Save(s => s with { Muted = on })));
        yield return Build.Field(captions, Build.Switch(captions, settings.Settings.Captions, on => Save(s => s with { Captions = on })), Build.Help(Texts.Get(Text.CaptionsHelp)));

        StackPanel Voices(Text text, string language, string? chosen, Func<SpeakingOptions, string?, SpeakingOptions> with)
        {
            var name = Texts.Get(text);
            return Build.Field(name, Build.Pick<string?>(name,
                [(null, Texts.Get(Text.BestVoice)), .. voices.Where(v => IsFor(v, language)).Select(v => ((string?)v.Id, v.Name))],
                chosen, id => Save(s => s with { Speaking = with(s.Speaking, id) })));
        }

        static bool IsFor(VoiceInfo voice, string language) => voice.Language.StartsWith(language, StringComparison.OrdinalIgnoreCase);
    }

    private StackPanel Pen()
    {
        var name = Texts.Get(Text.PenColour);
        return Build.Field(name, Build.Choose(name, [.. PenColours.All.Select(p =>
        {
            // The same stroke that underlines the page, so that one sees the ink and not a sample square.
            var line = new Path { Data = SlateWindow.Hand(), Stretch = Stretch.Fill, Width = 120, Height = 9, StrokeThickness = 5, Stroke = new SolidColorBrush(Colours.Parse(p.Colour)), VerticalAlignment = VerticalAlignment.Center };
            (line.StrokeStartLineCap, line.StrokeEndLineCap) = (PenLineCap.Round, PenLineCap.Round);
            var label = Texts.Get(p.Name);
            return (p.Colour, (UIElement)new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Children = { line, Build.Plain(label) } }, label);
        })], settings.Settings.PenColour, colour => Save(s => s with { PenColour = colour })), Build.Help(Texts.Get(Text.PenColourHelp)));
    }

    private void Save(Func<SarvSettings, SarvSettings> change) => Tell(settings.Change(change));
}
