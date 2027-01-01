using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Windows.System;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Sarv.Board;

/// <summary>
/// What the student can do with the board as a whole. It stands in the free edge at the bottom of a page, where nothing is
/// written.
/// </summary>
internal sealed partial class BoardToolbar : UserControl
{
    /// <summary>From the lower edge of the window to the upper edge of the toolbar. The edge of a page is 64.</summary>
    public const double Reach = Edge + Tall;

    private const double Edge = 9, Tall = 46;

    /// <summary>A piece of chalk in its holder, and what it has just drawn.</summary>
    private const string Chalk =
        "M 4.6,11.9 C 7.6,8.7 10.7,5.5 13.7,2.3 C 14.7,1.6 16.6,3.3 15.9,4.5 C 12.9,7.7 9.8,10.9 6.7,14 C 5.6,14.5 4.5,14.7 3.5,14.9 C 3.7,13.9 4,12.9 4.6,11.9 Z "
        + "M 11.5,4.7 C 12.2,5.3 12.9,6 13.6,6.8 M 1.4,17.1 C 4.6,16.6 7.6,17.5 10.6,16.8";

    /// <summary>An arrow that turns back.</summary>
    private const string Back =
        "M 6.5,2.9 C 5.1,4.2 3.7,5.6 2.3,7 C 3.8,8.3 5.2,9.6 6.7,10.8 M 2.8,7 C 7.6,6.5 15.6,6.2 15.9,11.1 C 16.1,15.1 11.6,15.7 7.2,15.4";

    /// <summary>An empty slate, and one more.</summary>
    private const string Empty =
        "M 1.6,3 C 6.4,2.4 11.8,2.5 16.4,2.8 C 16.8,6.8 16.7,11.2 16.3,15.2 C 11.4,15.7 6.2,15.6 1.9,15.1 C 1.5,11.2 1.4,7 1.6,3 Z "
        + "M 9.1,5.9 C 8.9,8 9,10.1 9.1,12.2 M 5.9,9.1 C 8,8.9 10.1,9 12.2,9.1";

    /// <summary>Two slates, one behind the other.</summary>
    private const string Slates =
        "M 1.4,5.6 C 5.4,5 9.6,5.1 13.2,5.4 C 13.6,8.8 13.5,12.6 13,16.2 C 9.2,16.7 5.2,16.6 1.8,16.1 C 1.3,12.6 1.2,9 1.4,5.6 Z "
        + "M 5.4,2.1 C 9.2,1.5 13.2,1.7 16.9,2 C 17.3,5.4 17.1,9 16.7,12.4";

    /// <summary>A screen, and what comes down from it onto the board.</summary>
    private const string Screen =
        "M 5,11.6 C 3.8,11.6 2.6,11.5 1.5,11.3 C 1.1,8.2 1.1,5 1.4,1.9 C 6.4,1.3 11.8,1.4 16.6,1.7 C 17,4.8 16.9,8.2 16.5,11.3 C 15.4,11.5 14.2,11.6 13,11.6 "
        + "M 9.1,7 C 8.9,10.2 9,13.4 9,16.4 M 5.9,13.6 C 7,14.5 8.1,15.5 9,16.6 C 9.9,15.5 11,14.4 12.1,13.5";

    /// <summary>A sheet that leaves through the top of a box.</summary>
    private const string Out =
        "M 9,11.6 C 8.9,8.4 9,5.2 9.1,1.9 M 5.7,5 C 6.8,4 7.9,2.9 9,1.7 C 10.1,2.9 11.2,4 12.4,5.1 "
        + "M 5,8.4 C 4,8.4 3.2,8.5 2.3,8.6 C 1.9,11 2,13.6 2.3,16.1 C 6.8,16.6 11.4,16.6 15.7,16.1 C 16.1,13.6 16.1,11 15.8,8.6 C 14.9,8.5 14,8.4 13.1,8.4";

    private readonly ChalkBrushes _brushes;
    private readonly Dictionary<(VirtualKey Key, bool WithControl), (ButtonBase Button, Action Press)> _keys = [];
    private (bool HasPen, bool CanUndo)? _shown;
    private readonly ToggleButton _pen = new();
    private readonly Button _undo = new();
    private readonly Button _keep = new() { Visibility = Visibility.Collapsed };
    private readonly Button _export = new() { Visibility = Visibility.Collapsed };

    public BoardToolbar(BoardWords words, ChalkBrushes brushes)
    {
        _brushes = brushes;
        (HorizontalAlignment, VerticalAlignment, Margin) = (HorizontalAlignment.Center, VerticalAlignment.Bottom, new(0, 0, 0, Edge));

        // The hand on this board, then the board as a whole.
        Dress(_pen, words.Pen, Chalk, VirtualKey.P, false, () => PenAsked?.Invoke());
        Dress(_undo, words.Undo, Back, VirtualKey.Z, true, () => UndoAsked?.Invoke());
        var (empty, boards) = (new Button(), new Button());
        Dress(empty, words.New, Empty, VirtualKey.N, true, () => NewAsked?.Invoke());
        Dress(boards, words.Boards, Slates, VirtualKey.B, false, () => ListAsked?.Invoke());
        Dress(_keep, words.KeepScreen, Screen, VirtualKey.K, false, () => KeepScreenAsked?.Invoke());
        Dress(_export, words.Export, Out, VirtualKey.E, false, () => ExportAsked?.Invoke());
        var between = ChalkBrushes.Drawn("M 1.2,0 C 0.6,7 1.6,14 1,21", brushes.Faint, 1.3);
        (between.Width, between.Height, between.Opacity, between.VerticalAlignment, between.Margin) = (2, 21, 0.6, VerticalAlignment.Center, new(6, 0, 6, 0));
        Content = new Border
        {
            Height = Tall, Padding = new(5), CornerRadius = new(Tall / 2), Background = brushes.Raised,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { _pen, _undo, between, empty, boards, _export, _keep } },
        };
        Show(hasPen: false, canUndo: false);
    }

    public event Action? PenAsked;

    public event Action? UndoAsked;

    public event Action? NewAsked;

    public event Action? ListAsked;

    public event Action? KeepScreenAsked;

    public event Action? ExportAsked;

    public bool CanKeepScreen
    {
        set => _keep.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    public bool CanExport
    {
        set => _export.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Comes at every movement of the hand, so it does only what is new.</summary>
    public void Show(bool hasPen, bool canUndo)
    {
        if (_shown == (hasPen, canUndo))
        {
            return;
        }

        _shown = (hasPen, canUndo);

        // It writes in the student's colour, and so it is marked with it.
        _pen.IsChecked = hasPen;
        var (sign, name) = ((Path, TextBlock))_pen.Tag;
        sign.Stroke = name.Foreground = hasPen ? _brushes.Student : _brushes.Writing;
        _undo.IsEnabled = canUndo;
        _undo.Opacity = canUndo ? 1 : 0.45;
    }

    /// <summary>Does what the button with this key does, if it is there.</summary>
    public bool Press(VirtualKey key, bool withControl)
    {
        if (!_keys.TryGetValue((key, withControl), out var known) || known.Button is not { IsEnabled: true, Visibility: Visibility.Visible })
        {
            return false;
        }

        known.Press();
        return true;
    }

    /// <summary>Goes softly and comes back at once. Nobody can press what they do not see.</summary>
    public void StepBack(bool isAway, bool hasMotion)
    {
        IsHitTestVisible = !isAway;
        var visual = ElementCompositionPreview.GetElementVisual(this);
        visual.StopAnimation("Opacity");
        if (!isAway || !hasMotion)
        {
            visual.Opacity = isAway ? 0 : 1;
            return;
        }

        var fading = visual.Compositor.CreateScalarKeyFrameAnimation();
        fading.Duration = TimeSpan.FromMilliseconds(500);
        fading.InsertKeyFrame(1, 0, visual.Compositor.CreateCubicBezierEasingFunction(new Vector2(0.4f, 0), new Vector2(0.6f, 1)));
        visual.StartAnimation("Opacity", fading);
    }

    private void Dress(ButtonBase button, string name, string sign, VirtualKey key, bool withControl, Action press)
    {
        var drawn = ChalkBrushes.Drawn(sign, _brushes.Writing, 1.7);
        (drawn.Width, drawn.Height, drawn.VerticalAlignment) = (18, 18, VerticalAlignment.Center);
        var text = new TextBlock { Text = name, FontFamily = ChalkBrushes.Hand, FontSize = 17, Foreground = _brushes.Writing, VerticalAlignment = VerticalAlignment.Center };
        (button.Height, button.Padding, button.CornerRadius) = (Tall - 10, new(14, 0, 16, 0), new((Tall - 10) / 2));
        (button.Content, button.Tag) = (new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9, Children = { drawn, text } }, (drawn, text));

        // After a click the keys are for the board, where Enter and the space bar mean something else.
        button.AllowFocusOnInteraction = false;
        _brushes.Dress(button);
        var shortcut = withControl ? $"Ctrl+{key}" : $"{key}";
        AutomationProperties.SetName(button, name);
        AutomationProperties.SetAcceleratorKey(button, shortcut);
        ToolTipService.SetToolTip(button, $"{name} ({shortcut})");
        button.Click += (_, _) => press();
        _keys[(key, withControl)] = (button, press);
    }
}
