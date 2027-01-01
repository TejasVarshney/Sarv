using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;

namespace Sarv.Board;

/// <summary>
/// The boards to choose from, over the one that is open. It is a part of the board's window and no window of its own, so
/// it is in pictures of the screen just as the board is.
/// </summary>
internal sealed partial class BoardListPanel : UserControl
{
    private const double Wide = 500, Tall = 620;

    /// <summary>A frame drawn by hand. It is stretched to any size, and its line stays as thin as it is.</summary>
    private const string Frame =
        "M 0.5,0.7 C 28,0.1 66,0.6 99.6,0.3 C 100.1,31 99.4,68 99.8,99.5 C 70,100 33,99.6 0.3,99.8 C 0.8,69 0,32 0.5,0.7 Z";

    /// <summary>A slate with two lines on it.</summary>
    private const string Slate =
        "M 1.6,3 C 6.4,2.4 11.8,2.5 16.4,2.8 C 16.8,6.8 16.7,11.2 16.3,15.2 C 11.4,15.7 6.2,15.6 1.9,15.1 C 1.5,11.2 1.4,7 1.6,3 Z "
        + "M 5,7.2 C 7.6,6.9 10.4,7 13,7.1 M 5.1,10.9 C 6.8,10.7 8.6,10.8 10.3,10.9";

    private const string Screen =
        "M 1.6,2.6 C 6.4,2 11.8,2.1 16.4,2.4 C 16.8,5.6 16.7,9.2 16.3,12.4 C 11.4,12.9 6.2,12.8 1.9,12.3 C 1.5,9.2 1.4,5.8 1.6,2.6 Z M 5.9,15.9 C 8,15.6 10.1,15.6 12.2,15.8";

    /// <summary>What was drawn round something on that screen.</summary>
    private const string Ring = "M 11.6,5.4 C 9.4,4.3 6.2,5.2 6,7.3 C 5.9,9.5 9,10.5 11.2,9.5 C 13.2,8.6 13,6 10.4,5";

    private const string Underline = "M 0,2.2 C 30,0.6 62,3.4 100,1.2";

    private readonly BoardWords _words;
    private readonly ChalkBrushes _brushes;
    private readonly Grid _paper;
    private readonly TextBlock _problem;
    private readonly TextBlock _none;
    private readonly ListViewItem _more;
    private BoardList? _shown;

    public BoardListPanel(BoardWords words, ChalkBrushes brushes)
    {
        (_words, _brushes) = (words, brushes);
        Visibility = Visibility.Collapsed;
        var title = new TextBlock { Text = words.Boards, FontFamily = ChalkBrushes.Hand, FontSize = 27, Foreground = brushes.Heading, Margin = new(28, 18, 28, 2) };
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        _problem = Plain(brushes.Student);
        AutomationProperties.SetLiveSetting(_problem, AutomationLiveSetting.Polite);
        _none = Plain(brushes.Faint);
        _none.Text = words.NoBoards;

        // The last entry, and no button below the list: there, screen readers and the arrow keys would not find it.
        _more = Row(new TextBlock
        {
            Text = words.MoreBoards, FontFamily = ChalkBrushes.Hand, FontSize = 17, Foreground = brushes.Faint, HorizontalAlignment = HorizontalAlignment.Center,
        }, words.MoreBoards);

        Entries = new()
        {
            SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = true, Padding = new(14, 4, 14, 10), ItemContainerTransitions = [],
            Resources = { ["ListViewItemBackgroundPointerOver"] = brushes.Hover, ["ListViewItemBackgroundPressed"] = brushes.Pressed },
        };
        AutomationProperties.SetName(Entries, words.Boards);
        Entries.ItemClick += (_, e) =>
        {
            if (((FrameworkElement)e.ClickedItem).Tag is KeptBoard board)
            {
                Chosen?.Invoke(board);
            }
            else
            {
                MoreAsked?.Invoke();
            }
        };

        var frame = ChalkBrushes.Drawn(Frame, brushes.Faint, 1.6);
        (frame.Stretch, frame.Fill) = (Stretch.Fill, brushes.Raised);
        _paper = new()
        {
            MaxWidth = Wide, MaxHeight = Tall, Margin = new(24, 76, 24, BoardToolbar.Reach + 12), VerticalAlignment = VerticalAlignment.Bottom,
            RowDefinitions = { Auto(), Auto(), Auto(), new() { Height = new(1, GridUnitType.Star) } },
        };

        // By itself the frame would take all the room there is. In a canvas it asks for none, and gets what the rest needs.
        var behind = new Canvas { Children = { frame } };
        _paper.SizeChanged += (_, e) => (frame.Width, frame.Height) = (e.NewSize.Width, e.NewSize.Height);
        Grid.SetRowSpan(behind, 4);
        Add(behind, 0);
        Add(title, 0);
        Add(_problem, 1);
        Add(_none, 2);
        Add(Entries, 3);

        // A click beside the list means the board again.
        var veil = new Border { Background = brushes.Veil };
        veil.PointerPressed += (_, _) => LeaveAsked?.Invoke();
        Content = new Grid { Children = { veil, _paper } };

        void Add(FrameworkElement part, int row)
        {
            Grid.SetRow(part, row);
            _paper.Children.Add(part);
        }

        static RowDefinition Auto() => new() { Height = GridLength.Auto };
    }

    public event Action? LeaveAsked;

    public event Action? MoreAsked;

    public event Action<KeptBoard>? Chosen;

    public bool IsThere => _shown is not null;

    /// <summary>What can have the keyboard.</summary>
    public ListView Entries { get; }

    /// <param name="list">Null takes it away.</param>
    public void Show(BoardList? list, bool hasMotion)
    {
        var (before, isNew) = (_shown, _shown is null);
        _shown = list;
        if (list is null)
        {
            Visibility = Visibility.Collapsed;
            Entries.Items.Clear();
            return;
        }

        // What is there already stays, and with it the place in the list and the keyboard.
        var kept = before is not null && before.Current == list.Current ? before.Boards.Zip(list.Boards).TakeWhile(b => b.First == b.Second).Count() : 0;
        while (Entries.Items.Count > kept)
        {
            Entries.Items.RemoveAt(kept);
        }

        foreach (var board in list.Boards.Skip(kept))
        {
            Entries.Items.Add(Entry(board, board.Path == list.Current));
        }

        if (list.HasMore)
        {
            Entries.Items.Add(_more);
        }

        _none.Visibility = If(list.Boards.Count == 0);
        _problem.Visibility = If(list.Problem is not null);
        _problem.Text = list.Problem ?? "";
        Visibility = Visibility.Visible;
        if (isNew && hasMotion)
        {
            Rise();
        }

        static Visibility If(bool isThere) => isThere ? Visibility.Visible : Visibility.Collapsed;
    }

    private static TextBlock Plain(Brush colour) => new() { FontSize = 14, TextWrapping = TextWrapping.Wrap, Foreground = colour, Margin = new(28, 2, 28, 8) };

    private ListViewItem Entry(KeptBoard board, bool isCurrent)
    {
        var sign = new Grid { Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Center, Children = { ChalkBrushes.Drawn(board.IsDrawing ? Screen : Slate, _brushes.Faint, 1.5) } };
        if (board.IsDrawing)
        {
            sign.Children.Add(ChalkBrushes.Drawn(Ring, _brushes.Student, 1.7));
        }

        var title = new TextBlock { Text = board.Title, FontFamily = ChalkBrushes.Hand, FontSize = 18, Foreground = _brushes.Writing, TextTrimming = TextTrimming.CharacterEllipsis };
        var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Children = { title } };
        if (isCurrent)
        {
            var line = ChalkBrushes.Drawn(Underline, _brushes.Heading, 2);
            (line.Stretch, line.Height, line.Width, line.Margin, line.HorizontalAlignment) = (Stretch.Fill, 4, 0, new(0, -5, 0, 0), HorizontalAlignment.Left);
            title.SizeChanged += (_, e) => line.Width = e.NewSize.Width;
            name.Children.Add(line);
        }

        var day = new TextBlock { Text = _words.Day(board.Changed), FontSize = 13, Foreground = _brushes.Faint, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(name, 1);
        Grid.SetColumn(day, 2);
        var row = new Grid
        {
            ColumnSpacing = 14, Children = { sign, name, day },
            ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = new(1, GridUnitType.Star) }, new() { Width = GridLength.Auto } },
        };
        row.Tag = board;
        return Row(row, $"{board.Title}, {day.Text}");
    }

    /// <param name="content">Its tag says which board it is for.</param>
    private ListViewItem Row(FrameworkElement content, string name)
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
    private void Rise()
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
