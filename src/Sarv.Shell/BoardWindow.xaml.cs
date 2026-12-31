using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Sarv.Shell.Island;
using Sarv.Shell.Logic;
using Windows.UI.ViewManagement;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Sarv.Shell;

/// <param name="Name">On the slate.</param>
/// <param name="Title">Above the page.</param>
internal sealed record BoardPage(string Name, string Title, Func<IEnumerable<UIElement>> Make);

/// <summary>
/// Sarv's window for settings and the first start: names in chalk on a slate, the page beside it. The page being read
/// is underlined by the student's own pen.
/// </summary>
internal sealed partial class BoardWindow : Window
{
    /// <summary>A line drawn by hand, from 0 to 100 in width.</summary>
    private const string Stroke = "<Geometry xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>M 0,3.2 C 12,1.6 30,1.2 48,2.4 S 82,4 100,1.8</Geometry>";
    private static readonly TimeSpan Drawing = TimeSpan.FromMilliseconds(220);

    private readonly IReadOnlyList<BoardPage> _pages;
    private readonly bool _canChoose;
    private HICON _icon;
    private int _shown = -1;

    /// <param name="canChoose">False when the pages come one after another, and the names only show how far one is.</param>
    public BoardWindow(string title, IReadOnlyList<BoardPage> pages, string penColour, bool canChoose)
    {
        InitializeComponent();
        OutOfPictures.Keep(WinRT.Interop.WindowNative.GetWindowHandle(this));
        (_pages, _canChoose) = (pages, canChoose);
        Title = title;
        ExtendsContentIntoTitleBar = true;
        foreach (var page in pages)
        {
            var name = new TextBlock
            {
                Text = page.Name, FontSize = 19, FontFamily = (FontFamily)Application.Current.Resources["HandFont"],
                Foreground = (Brush)Application.Current.Resources["ChalkBrush"], HorizontalAlignment = HorizontalAlignment.Left,
            };
            var line = new Path { Height = 6, Margin = new(-2, -6, 0, 0), StrokeThickness = 3, Data = Hand(), Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Left };
            name.SizeChanged += (_, e) => line.Width = e.NewSize.Width + 8;
            (line.StrokeStartLineCap, line.StrokeEndLineCap) = (PenLineCap.Round, PenLineCap.Round);
            var item = new ListViewItem { Content = new StackPanel { Children = { name, line } } };
            AutomationProperties.SetName(item, page.Name);
            Rail.Items.Add(item);
        }

        PenColour = penColour;
        Rail.IsHitTestVisible = canChoose;
        Rail.IsTabStop = canChoose;
        Rail.TabNavigation = canChoose ? Microsoft.UI.Xaml.Input.KeyboardNavigationMode.Once : Microsoft.UI.Xaml.Input.KeyboardNavigationMode.Local;
        AutomationProperties.SetName(Rail, title);

        PutOnScreen();
        Closed += (_, _) =>
        {
            Left?.Invoke();
            PInvoke.DestroyIcon(_icon);
        };
    }

    /// <summary>The page on show goes away, also when the window closes.</summary>
    public event Action? Left;

    public string PenColour
    {
        set
        {
            foreach (ListViewItem item in Rail.Items.Cast<ListViewItem>())
            {
                LineOf(item).Stroke = new SolidColorBrush(Colours.Parse(value));
            }

            SetIcon(PenColours.Read(value));
        }
    }

    /// <summary>For checks that look at the lower part of a long page.</summary>
    public void ScrollToEnd() => Scroll.ChangeView(null, Scroll.ScrollableHeight, null, disableAnimation: true);

    /// <summary>
    /// The student asked for it, so it comes to the front. Windows allows that only right after a click on something of
    /// ours; otherwise it would open below their windows, where nobody sees it.
    /// </summary>
    public void ComeToFront()
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } small)
        {
            small.Restore();
        }

        Activate();
        PutAbove();
    }

    /// <summary>Above the windows that are there now, without taking the keyboard. The next one that is clicked covers it.</summary>
    public void PutAbove()
    {
        var presenter = (OverlappedPresenter)AppWindow.Presenter;
        presenter.IsAlwaysOnTop = true;
        presenter.IsAlwaysOnTop = false;
    }

    public UIElement? Footer
    {
        set => Bottom.Child = value;
    }

    public FrameworkElement Everything => Root;

    /// <summary>Hand-drawn, because a ruler would not say whose pen it is.</summary>
    public static Geometry Hand() => (Geometry)XamlReader.Load(Stroke);

    public void Show(int page)
    {
        if (_canChoose && Rail.SelectedIndex != page)
        {
            Rail.SelectedIndex = page;
            return; // and comes back here
        }

        Fill(page);
    }

    /// <param name="message">What went wrong with the last change; null when it went well.</param>
    public void Tell(string? message)
    {
        Trouble.Message = message ?? "";
        Trouble.IsOpen = message is not null;
    }

    private static Path LineOf(ListViewItem item) => (Path)((StackPanel)item.Content).Children[1];

    private void OnChosen(object sender, SelectionChangedEventArgs e)
    {
        if (Rail.SelectedIndex >= 0)
        {
            Fill(Rail.SelectedIndex);
        }
    }

    private void Fill(int index)
    {
        var isOther = index != _shown;
        Left?.Invoke();
        _shown = index;
        Tell(null);
        Page.Children.Clear();
        var page = _pages[index];
        Page.Children.Add(new TextBlock { Text = page.Title, Style = (Style)Application.Current.Resources["PageTitleStyle"], Margin = new(0, 0, 0, -8) });
        foreach (var part in page.Make())
        {
            Page.Children.Add(part);
        }

        if (isOther)
        {
            Scroll.ChangeView(null, 0, null, disableAnimation: true);
        }

        for (var i = 0; i < Rail.Items.Count; i++)
        {
            var item = (ListViewItem)Rail.Items[i];
            var line = LineOf(item);
            line.Opacity = i == index ? 1 : 0;
            ((StackPanel)item.Content).Opacity = _canChoose || i <= index ? 1 : 0.5;
            if (i == index && isOther)
            {
                Draw(line);
            }
        }
    }

    /// <summary>The pen draws the line from left to right, once, as the answer to choosing the page.</summary>
    private static void Draw(Path line)
    {
        if (!new UISettings().AnimationsEnabled)
        {
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(line);
        var clip = visual.Compositor.CreateRectangleClip();
        (clip.Top, clip.Bottom, clip.Left) = (-6, 12, -6);
        visual.Clip = clip;
        var drawing = visual.Compositor.CreateScalarKeyFrameAnimation();
        drawing.Duration = Drawing;
        drawing.InsertKeyFrame(0, 0);
        drawing.InsertKeyFrame(1, 180, visual.Compositor.CreateCubicBezierEasingFunction(new Vector2(0.3f, 0.6f), new Vector2(0.4f, 1)));
        clip.StartAnimation("Right", drawing);
    }

    private void PutOnScreen()
    {
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var scale = PInvoke.GetDpiForWindow((global::Windows.Win32.Foundation.HWND)WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        var (width, height) = ((int)Math.Min(780 * scale, area.Width * 0.95), (int)Math.Min(700 * scale, area.Height * 0.9));
        AppWindow.MoveAndResize(new(area.X + ((area.Width - width) / 2), area.Y + ((area.Height - height) / 2), width, height));
    }

    private void SetIcon(int ink)
    {
        var old = _icon;
        _icon = SarvIcon.Make(64, ink, isPaused: false);
        AppWindow.SetIcon(Win32Interop.GetIconIdFromIcon(_icon));
        PInvoke.DestroyIcon(old);
    }
}
