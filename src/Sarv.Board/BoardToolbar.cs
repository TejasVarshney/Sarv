using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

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

    /// <summary>Two slates, one behind the other.</summary>
    private const string Slates =
        "M 1.4,5.6 C 5.4,5 9.6,5.1 13.2,5.4 C 13.6,8.8 13.5,12.6 13,16.2 C 9.2,16.7 5.2,16.6 1.8,16.1 C 1.3,12.6 1.2,9 1.4,5.6 Z "
        + "M 5.4,2.1 C 9.2,1.5 13.2,1.7 16.9,2 C 17.3,5.4 17.1,9 16.7,12.4";

    /// <summary>A screen, and what comes down from it onto the board.</summary>
    private const string Screen =
        "M 5,11.6 C 3.8,11.6 2.6,11.5 1.5,11.3 C 1.1,8.2 1.1,5 1.4,1.9 C 6.4,1.3 11.8,1.4 16.6,1.7 C 17,4.8 16.9,8.2 16.5,11.3 C 15.4,11.5 14.2,11.6 13,11.6 "
        + "M 9.1,7 C 8.9,10.2 9,13.4 9,16.4 M 5.9,13.6 C 7,14.5 8.1,15.5 9,16.6 C 9.9,15.5 11,14.4 12.1,13.5";

    private readonly Button _keep;

    public BoardToolbar(BoardWords words, ChalkBrushes brushes)
    {
        _keep = Make(words.KeepScreen, Screen, () => KeepScreenAsked?.Invoke());
        _keep.Visibility = Visibility.Collapsed;
        (HorizontalAlignment, VerticalAlignment, Margin) = (HorizontalAlignment.Center, VerticalAlignment.Bottom, new(0, 0, 0, Edge));
        Content = new Border
        {
            Height = Tall, Padding = new(5), CornerRadius = new(Tall / 2), Background = brushes.Raised,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 2, Children = { Make(words.Boards, Slates, () => ListAsked?.Invoke()), _keep },
            },
        };

        Button Make(string name, string sign, Action pressed)
        {
            var drawn = ChalkBrushes.Drawn(sign, brushes.Writing, 1.7);
            (drawn.Width, drawn.Height, drawn.VerticalAlignment) = (18, 18, VerticalAlignment.Center);
            var button = new Button
            {
                Height = Tall - 10, Padding = new(14, 0, 16, 0), CornerRadius = new((Tall - 10) / 2),
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 9,
                    Children = { drawn, new TextBlock { Text = name, FontFamily = ChalkBrushes.Hand, FontSize = 17, Foreground = brushes.Writing, VerticalAlignment = VerticalAlignment.Center } },
                },
            };
            brushes.Dress(button);
            AutomationProperties.SetName(button, name);
            button.Click += (_, _) => pressed();
            return button;
        }
    }

    public event Action? ListAsked;

    public event Action? KeepScreenAsked;

    public bool CanKeepScreen
    {
        set => _keep.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }
}
