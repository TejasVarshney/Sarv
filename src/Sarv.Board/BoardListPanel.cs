using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Sarv.Board;

/// <summary>The boards to choose from, over the one that is open.</summary>
internal sealed partial class BoardListPanel : BoardPanel
{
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
    private readonly TextBlock _problem;
    private readonly TextBlock _none;
    private readonly ListViewItem _more;
    private BoardList? _shown;

    public BoardListPanel(BoardWords words, ChalkBrushes brushes)
        : base(words.Boards, brushes, wide: 500)
    {
        (_words, _brushes) = (words, brushes);
        _problem = Plain(brushes.Student);
        AutomationProperties.SetLiveSetting(_problem, AutomationLiveSetting.Polite);
        _none = Plain(brushes.Faint);
        _none.Text = words.NoBoards;

        // The last entry, and no button below the list: there, screen readers and the arrow keys would not find it.
        _more = RowOf(new TextBlock
        {
            Text = words.MoreBoards, FontFamily = ChalkBrushes.Hand, FontSize = 17, Foreground = brushes.Faint, HorizontalAlignment = HorizontalAlignment.Center,
        }, words.MoreBoards);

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

        Add(_problem, 1);
        Add(_none, 2);
    }

    public event Action? MoreAsked;

    public event Action<KeptBoard>? Chosen;

    public override bool IsThere => _shown is not null;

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
        return RowOf(row, $"{board.Title}, {day.Text}");
    }
}
