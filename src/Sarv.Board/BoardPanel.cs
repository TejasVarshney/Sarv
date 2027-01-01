using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;

namespace Sarv.Board;

/// <summary>
/// Something to choose from, over the board. It is a part of the board's window and no window of its own, so it is in
/// pictures of the screen just as the board is.
/// </summary>
internal abstract partial class BoardPanel : UserControl
{
    private const double Tall = 620;

    /// <summary>A frame drawn by hand. It is stretched to any size, and its line stays as thin as it is.</summary>
    private const string Frame =
        "M 0.5,0.7 C 28,0.1 66,0.6 99.6,0.3 C 100.1,31 99.4,68 99.8,99.5 C 70,100 33,99.6 0.3,99.8 C 0.8,69 0,32 0.5,0.7 Z";

    private readonly ChalkBrushes _brushes;
    private readonly Grid _paper;

    protected BoardPanel(string name, ChalkBrushes brushes, double wide)
    {
        _brushes = brushes;
        Visibility = Visibility.Collapsed;
        var title = new TextBlock { Text = name, FontFamily = ChalkBrushes.Hand, FontSize = 27, Foreground = brushes.Heading, Margin = new(28, 18, 28, 2) };
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        Entries = new()
        {
            SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = true, Padding = new(14, 4, 14, 10), ItemContainerTransitions = [],
            Resources = { ["ListViewItemBackgroundPointerOver"] = brushes.Hover, ["ListViewItemBackgroundPressed"] = brushes.Pressed },
        };
        AutomationProperties.SetName(Entries, name);

        var frame = ChalkBrushes.Drawn(Frame, brushes.Faint, 1.6);
        (frame.Stretch, frame.Fill) = (Stretch.Fill, brushes.Raised);
        _paper = new()
        {
            MaxWidth = wide, MaxHeight = Tall, Margin = new(24, 76, 24, BoardToolbar.Reach + 12), VerticalAlignment = VerticalAlignment.Bottom,
            RowDefinitions = { Auto(), Auto(), Auto(), new() { Height = new(1, GridUnitType.Star) } },
        };

        // By itself the frame would take all the room there is. In a canvas it asks for none, and gets what the rest needs.
        var behind = new Canvas { Children = { frame } };
        _paper.SizeChanged += (_, e) => (frame.Width, frame.Height) = (e.NewSize.Width, e.NewSize.Height);
        Grid.SetRowSpan(behind, 4);
        Add(behind, 0);
        Add(title, 0);
        Add(Entries, 3);

        // A click beside it means the board again.
        var veil = new Border { Background = brushes.Veil };
        veil.PointerPressed += (_, _) => LeaveAsked?.Invoke();
        Content = new Grid { Children = { veil, _paper } };

        static RowDefinition Auto() => new() { Height = GridLength.Auto };
    }

    public event Action? LeaveAsked;

    /// <summary>What can have the keyboard.</summary>
    public ListView Entries { get; }

    public abstract bool IsThere { get; }

    /// <param name="row">1 or 2. The title is above those, and the entries are below.</param>
    protected void Add(FrameworkElement part, int row)
    {
        Grid.SetRow(part, row);
        _paper.Children.Add(part);
    }

    /// <param name="content">Its tag says what it is for.</param>
    protected ListViewItem RowOf(FrameworkElement content, string name)
    {
        var row = new ListViewItem
        {
            Content = content, Tag = content.Tag, MinHeight = 46, Padding = new(14, 0, 14, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch,
            FocusVisualPrimaryBrush = _brushes.Writing, FocusVisualSecondaryBrush = _brushes.Board,
        };
        AutomationProperties.SetName(row, name);
        return row;
    }

    /// <summary>It comes up from the button that was pressed.</summary>
    protected void Rise()
    {
        ElementCompositionPreview.SetIsTranslationEnabled(_paper, true);
        var visual = ElementCompositionPreview.GetElementVisual(_paper);
        var compositor = visual.Compositor;
        var soft = compositor.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0.8f), new Vector2(0.3f, 1));
        var time = TimeSpan.FromMilliseconds(180);
        var up = compositor.CreateScalarKeyFrameAnimation();
        up.Duration = time;
        up.InsertKeyFrame(0, 14);
        up.InsertKeyFrame(1, 0, soft);
        var clear = compositor.CreateScalarKeyFrameAnimation();
        clear.Duration = time;
        clear.InsertKeyFrame(0, 0);
        clear.InsertKeyFrame(1, 1, soft);
        visual.StartAnimation("Translation.Y", up);
        visual.StartAnimation("Opacity", clear);
    }
}
