using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Sarv.Shell.Logic;

namespace Sarv.Shell.Settings;

/// <summary>The few forms that all pages are made of.</summary>
internal static class Build
{
    public static TextBlock Head(string text) => Words(text, "HeadStyle");

    public static TextBlock Plain(string text) => Words(text, "PlainStyle");

    public static TextBlock Help(string text) => Words(text, "HelpStyle");

    /// <summary>A name, what can be chosen, and what one should know about it.</summary>
    public static StackPanel Field(string name, params UIElement?[] parts) => Group([Head(name), .. parts]);

    /// <summary>The same where the page or the button says already what it is.</summary>
    public static StackPanel Group(params UIElement?[] parts)
    {
        var field = new StackPanel { Spacing = 8 };
        foreach (var part in parts.OfType<UIElement>())
        {
            field.Children.Add(part);
        }

        return field;
    }

    public static ComboBox Pick<T>(string name, IReadOnlyList<(T Value, string Label)> all, T now, Action<T> chosen)
    {
        var box = new ComboBox { MinWidth = 280, ItemsSource = all.Select(a => a.Label).ToArray() };
        AutomationProperties.SetName(box, name);
        box.SelectedIndex = Math.Max(0, all.ToList().FindIndex(a => Equals(a.Value, now)));
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex >= 0)
            {
                chosen(all[box.SelectedIndex].Value);
            }
        };
        return box;
    }

    /// <param name="now">Not in the list when nothing is chosen yet.</param>
    public static StackPanel Choose<T>(string name, IReadOnlyList<(T Value, UIElement Label, string Spoken)> all, T now, Action<T> chosen)
    {
        var group = Guid.NewGuid().ToString();
        var panel = new StackPanel { Spacing = 2 };
        foreach (var (value, label, spoken) in all)
        {
            var button = new RadioButton { Content = label, GroupName = group, IsChecked = Equals(value, now), HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(button, $"{name}: {spoken}");
            button.Checked += (_, _) => chosen(value);
            panel.Children.Add(button);
        }

        return panel;
    }

    public static StackPanel Choose<T>(string name, IReadOnlyList<(T Value, string Label)> all, T now, Action<T> chosen) =>
        Choose(name, [.. all.Select(a => (a.Value, (UIElement)Plain(a.Label), a.Label))], now, chosen);

    public static ToggleSwitch Switch(string name, bool now, Action<bool> changed)
    {
        var made = new ToggleSwitch { IsOn = now, OnContent = Texts.Get(Text.On), OffContent = Texts.Get(Text.Off) };
        AutomationProperties.SetName(made, name);
        made.Toggled += (_, _) => changed(made.IsOn);
        return made;
    }

    public static Button Press(string label, Action pressed)
    {
        var made = new Button { Content = label };
        made.Click += (_, _) => pressed();
        return made;
    }

    /// <summary>Opens a folder, or a page of Windows' settings.</summary>
    public static void Open(string target)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException)
        {
            Trace.TraceWarning($"Something could not be opened: {e}");
        }
    }

    /// <summary>Opens the folder of a file, with the file chosen in it.</summary>
    public static void ShowInFolder(string file)
    {
        try
        {
            using var _ = Process.Start("explorer.exe", $"/select,\"{file}\"");
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            Trace.TraceWarning($"A folder could not be opened: {e}");
        }
    }

    private static TextBlock Words(string text, string style) => new() { Text = text, Style = (Style)Application.Current.Resources[style] };
}
