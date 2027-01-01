using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Sarv.Board;

/// <summary>The choice of how to export the board.</summary>
internal sealed partial class BoardExportPanel : BoardPanel
{
    /// <summary>A hill and the sun in a frame.</summary>
    private const string Picture =
        "M 1.6,2.6 C 6.4,2 11.8,2.1 16.4,2.4 C 16.8,6.4 16.7,11.2 16.3,15 C 11.4,15.5 6.2,15.4 1.9,14.9 C 1.5,11.2 1.4,6.6 1.6,2.6 Z "
        + "M 2.4,12.6 C 4.4,10.4 5.8,8.6 7.2,7.6 C 8.9,9 10.2,11 11.4,12.2 C 12.3,11.2 13,10.6 13.7,10.2 C 14.6,11 15.2,11.8 15.8,12.6 M 12.1,5.6 C 12.9,5.3 13.4,6.4 12.6,6.8 C 11.8,7 11.4,6 12.1,5.6";

    /// <summary>A sheet with a folded corner and some lines.</summary>
    private const string Sheet =
        "M 3.4,1.5 C 6,1.2 8.6,1.2 11,1.4 C 12.4,2.7 13.7,4.1 14.9,5.5 C 15.2,9.2 15.1,13 14.8,16.5 C 11,16.9 7.2,16.8 3.6,16.5 C 3.1,11.6 3.1,6.4 3.4,1.5 Z "
        + "M 10.8,1.6 C 10.7,3 10.8,4.4 10.9,5.6 C 12.2,5.7 13.5,5.7 14.7,5.6 M 5.9,9.2 C 8,8.9 10.2,9 12.2,9.1 M 6,12.6 C 7.7,12.4 9.4,12.5 11,12.6";

    private readonly ChalkBrushes _brushes;

    public BoardExportPanel(BoardWords words, ChalkBrushes brushes)
        : base(words.Export, brushes, wide: 420)
    {
        _brushes = brushes;
        Entries.Items.Add(Entry(ExportKind.Picture, Picture, words.ExportPicture, words.ExportPictureHelp));
        Entries.Items.Add(Entry(ExportKind.Pdf, Sheet, words.ExportPdf, words.ExportPdfHelp));
        Entries.ItemClick += (_, e) => Chosen?.Invoke((ExportKind)((FrameworkElement)e.ClickedItem).Tag);
    }

    public event Action<ExportKind>? Chosen;

    public override bool IsThere => Visibility == Visibility.Visible;

    public void Show(bool isThere, bool hasMotion)
    {
        if (isThere == IsThere)
        {
            return;
        }

        Visibility = isThere ? Visibility.Visible : Visibility.Collapsed;
        if (isThere && hasMotion)
        {
            Rise();
        }
    }

    private ListViewItem Entry(ExportKind kind, string sign, string name, string help)
    {
        var drawn = ChalkBrushes.Drawn(sign, _brushes.Faint, 1.5);
        (drawn.Width, drawn.Height, drawn.VerticalAlignment) = (18, 18, VerticalAlignment.Center);
        var title = new TextBlock { Text = name, FontFamily = ChalkBrushes.Hand, FontSize = 18, Foreground = _brushes.Writing, VerticalAlignment = VerticalAlignment.Center };
        var more = new TextBlock { Text = help, FontSize = 13, Foreground = _brushes.Faint, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        Grid.SetColumn(title, 1);
        Grid.SetColumn(more, 2);
        return RowOf(new Grid
        {
            Tag = kind, ColumnSpacing = 14, Children = { drawn, title, more },
            ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto }, new() { Width = new(1, GridUnitType.Star) } },
        }, $"{name}, {help}");
    }
}
