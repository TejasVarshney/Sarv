using System.Diagnostics;
using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Sarv.Core.Geometry;
using Sarv.Shell.Logic;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Shell.Island;

/// <summary>
/// The window of the island. It floats over everything, lets every click beside the pill through, is never in a
/// picture of the screen, and takes the keyboard only when <see cref="TakeKeyboard"/> is called. The window itself
/// keeps its size; what changes is the pill in it and the region that Windows cuts out around the pill.
/// </summary>
internal sealed partial class IslandWindow : Window
{
    /// <summary>
    /// A new region counts at once, but a drawing reaches the screen some frames later. So the region covers the shapes
    /// of the last moments too, or a shrinking pill would lose its ends, and those of the next frames for a growing one.
    /// </summary>
    private static readonly TimeSpan DrawingDelay = TimeSpan.FromMilliseconds(60);
    private static readonly TimeSpan DrawingAhead = TimeSpan.FromMilliseconds(20);
    private static readonly TimeSpan MovingStep = TimeSpan.FromMilliseconds(16);

    /// <summary>One content goes while the next one comes.</summary>
    private static readonly TimeSpan Crossing = TimeSpan.FromMilliseconds(120);

    private readonly HWND _window;
    private readonly SUBCLASSPROC _onMessage;

    // Width, Height and Top of the pill, moved by the compositor. The springs here only know where they are.
    private readonly CompositionPropertySet _moving;
    private readonly List<(RectangleClip Clip, float Inside)> _rounded = [];
    private readonly Spring _width = new(44);
    private readonly Spring _height = new(12);
    private readonly Spring _top = new(IslandPlace.FromTop);
    private IslandPlace _place;
    private readonly Queue<(long At, Pill Pill)> _recent = [];
    private RectD? _cut;
    private long _lastFrame;
    private HWND _before;
    private HWND _students;

    public IslandWindow(MonitorInfo monitor)
    {
        InitializeComponent();
        Monitor = monitor;
        _place = new(monitor.Bounds, monitor.Scale);
        _window = (HWND)WinRT.Interop.WindowNative.GetWindowHandle(this);
        _onMessage = OnMessage;
        PrepareWindow();
        SystemBackdrop = new NoBackdrop();

        var compositor = ElementCompositionPreview.GetElementVisual(Shape).Compositor;
        var pill = compositor.CreateContainerVisual();
        pill.RelativeSizeAdjustment = Vector2.One;
        _moving = compositor.CreatePropertySet();
        Jump();
        AddLayer(pill, Colour("SlateEdgeColor")).Clip = Rounded(0);
        AddLayer(pill, Colour("SlateColor")).Clip = Rounded(1);
        ElementCompositionPreview.SetElementChildVisual(Shape, pill);
        ElementCompositionPreview.GetElementVisual(Clip).Clip = Rounded(1);

        Root.PointerEntered += (_, _) => PointerCame?.Invoke();
        Root.PointerExited += (_, _) => PointerWent?.Invoke();
        Root.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnPressed), handledEventsToo: true);
        Root.KeyDown += (_, e) =>
        {
            if (e.Key == global::Windows.System.VirtualKey.Escape)
            {
                e.Handled = true;
                EscapePressed?.Invoke();
            }
        };
        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated)
            {
                KeyboardLost?.Invoke();
            }
        };
        Root.Loaded += (_, _) =>
        {
            FitScale();
            Root.XamlRoot.Changed += (_, _) => FitScale();
        };
        Place();
    }

    /// <summary>The pointer is on the pill. <see cref="PointerWent"/> when it left.</summary>
    public event Action? PointerCame;

    public event Action? PointerWent;

    /// <summary>The student clicked on the pill, but not on one of its buttons.</summary>
    public event Action? Clicked;

    /// <summary>The student went to another window.</summary>
    public event Action? KeyboardLost;

    public event Action? EscapePressed;

    /// <summary>A monitor got another size, scaling or place.</summary>
    public event Action? DisplayChanged;

    public MonitorInfo Monitor { get; private set; }

    public nint Handle => _window;

    public Pill Pill => new(_width.Value, _height.Value, _top.Value);

    /// <summary>The pill in screen pixels.</summary>
    public RectD PillOnScreen
    {
        get
        {
            var (pill, window) = (_place.InWindow(Pill), _place.Window);
            return pill with { X = pill.X + window.X, Y = pill.Y + window.Y };
        }
    }

    public double Scale => _place.Scale;

    public double Widest => _place.Widest;

    /// <summary>Appears without taking the keyboard from the student's app.</summary>
    public void Appear()
    {
        PInvoke.ShowWindow(_window, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);
        PInvoke.InvalidateRect(_window, (RECT?)null, true);
    }

    /// <summary>Puts something else in the pill, and gives the pill the size for it.</summary>
    /// <param name="fit">Tells the size, once the contents are in the window.</param>
    public void Show(UIElement contents, Func<Pill> fit, bool isMoving)
    {
        foreach (var old in Clip.Children.ToArray())
        {
            old.IsHitTestVisible = false;
            if (!isMoving)
            {
                Clip.Children.Remove(old);
                continue;
            }

            var compositor = ElementCompositionPreview.GetElementVisual(old).Compositor;
            var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
            Fade(old, 0);
            batch.Completed += (_, _) => Clip.Children.Remove(old);
            batch.End();
        }

        Clip.Children.Add(contents);
        if (isMoving)
        {
            ElementCompositionPreview.GetElementVisual(contents).Opacity = 0;
            Fade(contents, 1);
        }

        contents.UpdateLayout();
        ChangeTo(fit(), atOnce: !isMoving);
    }

    public void MoveTo(MonitorInfo monitor)
    {
        Monitor = monitor;
        _place = new(monitor.Bounds, monitor.Scale);
        Place();
    }

    public void ChangeTo(Pill pill, bool atOnce)
    {
        (_width.Target, _height.Target, _top.Target) = (pill.Width, pill.Height, pill.Top);
        if (atOnce)
        {
            _width.JumpTo(pill.Width);
            _height.JumpTo(pill.Height);
            _top.JumpTo(pill.Top);
            Jump();
        }
        else
        {
            Move("Width", _width);
            Move("Height", _height);
            Move("Top", _top);
        }

        Cut();
        if (_lastFrame == 0)
        {
            _lastFrame = Stopwatch.GetTimestamp();
            CompositionTarget.Rendering += OnFrame;
        }
    }

    /// <summary>
    /// Notes the window the student works in. When they click Sarv's icon, the taskbar is in front, and that is not where
    /// they want to go on typing.
    /// </summary>
    public void RememberFront()
    {
        // The icon's window is in front while its menu is open, but cannot be seen.
        var front = PInvoke.GetForegroundWindow();
        if (front.IsNull || front == _window || !PInvoke.IsWindowVisible(front))
        {
            return;
        }

        Span<char> name = stackalloc char[64];
        if (name[..PInvoke.GetClassName(front, name)] is not ("Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland"))
        {
            _students = front;
        }
    }

    /// <summary>The student clicked to type. Windows allows this only right after a click on something of ours.</summary>
    /// <returns>Whether the island has the keyboard now.</returns>
    public bool TakeKeyboard()
    {
        if (PInvoke.GetForegroundWindow() == _window)
        {
            return true;
        }

        RememberFront();
        _before = _students;
        PInvoke.SetForegroundWindow(_window);
        return PInvoke.GetForegroundWindow() == _window;
    }

    /// <summary>The student's window gets the keyboard back, unless they went elsewhere themselves.</summary>
    public void GiveKeyboardBack()
    {
        if (PInvoke.GetForegroundWindow() == _window && PInvoke.IsWindow(_before))
        {
            PInvoke.SetForegroundWindow(_before);
        }

        _before = default;
    }

    private static global::Windows.UI.Color Colour(string name) => (global::Windows.UI.Color)Application.Current.Resources[name];

    private static void Fade(UIElement element, float to)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var fade = visual.Compositor.CreateScalarKeyFrameAnimation();
        fade.Duration = Crossing;
        fade.InsertKeyFrame(1, to);
        visual.StartAnimation("Opacity", fade);
    }

    /// <summary>
    /// Everything is laid out in the units of the island's monitor. WinUI follows a new scaling some moments later, and
    /// not at all when a check asks for one that the monitor does not have.
    /// </summary>
    private void FitScale()
    {
        var by = Root.XamlRoot is { } root ? Scale / root.RasterizationScale : 1;
        (Root.Width, Root.Height) = (_place.Window.Width / Scale, _place.Window.Height / Scale);
        Root.RenderTransform = Math.Abs(by - 1) < 0.001 ? null : new ScaleTransform { ScaleX = by, ScaleY = by };
    }

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        for (var at = e.OriginalSource as DependencyObject; at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (at is Microsoft.UI.Xaml.Controls.Button)
            {
                return;
            }
        }

        Clicked?.Invoke();
    }

    /// <summary>A surface of one colour. A drawn shape would have to be painted again at every size.</summary>
    private static SpriteVisual AddLayer(ContainerVisual to, global::Windows.UI.Color colour)
    {
        var layer = to.Compositor.CreateSpriteVisual();
        layer.RelativeSizeAdjustment = Vector2.One;
        layer.Brush = to.Compositor.CreateColorBrush(colour);
        to.Children.InsertAtTop(layer);
        return layer;
    }

    /// <summary>The shape of the pill, wherever the compositor has it.</summary>
    /// <param name="inside">How much smaller, on each side.</param>
    private RectangleClip Rounded(float inside)
    {
        var compositor = _moving.Compositor;
        var clip = compositor.CreateRectangleClip();
        Follow("Left", "(p.Window - p.Width) / 2 + inside");
        Follow("Right", "(p.Window + p.Width) / 2 - inside");
        Follow("Top", "p.Top + inside");
        Follow("Bottom", "p.Top + p.Height - inside");
        _rounded.Add((clip, inside));
        return clip;

        void Follow(string property, string formula)
        {
            var animation = compositor.CreateExpressionAnimation(formula);
            animation.SetReferenceParameter("p", _moving);
            animation.SetScalarParameter("inside", inside);
            clip.StartAnimation(property, animation);
        }
    }

    private unsafe void PrepareWindow()
    {
        // Before it can be seen for the first time.
        OutOfPictures.Keep(_window);
        PInvoke.SetWindowSubclass(_window, _onMessage, 1, 0);
        var presenter = OverlappedPresenter.Create();
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsResizable = false;
        presenter.IsAlwaysOnTop = true;
        AppWindow.SetPresenter(presenter);
        AppWindow.IsShownInSwitchers = false;
        PInvoke.SetWindowLongPtr(_window, WINDOW_LONG_PTR_INDEX.GWL_STYLE, unchecked((nint)(uint)WINDOW_STYLE.WS_POPUP));
        PInvoke.SetWindowLongPtr(_window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, (nint)(uint)(
            WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_TOPMOST));
        fixed (char* notFullScreen = "NonRudeHWND")
        {
            PInvoke.SetProp(_window, notFullScreen, new HANDLE(1));
        }

        // WinUI asked for round corners, which come with an edge and a shadow round the whole window, also where the
        // region cut it away.
        var (square, noEdge) = (DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_DONOTROUND, PInvoke.DWMWA_COLOR_NONE);
        PInvoke.DwmSetWindowAttribute(_window, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &square, sizeof(int));
        PInvoke.DwmSetWindowAttribute(_window, DWMWINDOWATTRIBUTE.DWMWA_BORDER_COLOR, &noEdge, sizeof(uint));

        // Windows mixes the window with what is below only when it has "blur", here on an area that does not exist.
        var nothing = PInvoke.CreateRectRgn(-2, -2, -1, -1);
        PInvoke.DwmExtendFrameIntoClientArea(_window, default(MARGINS)).ThrowOnFailure();
        PInvoke.DwmEnableBlurBehindWindow(_window, new DWM_BLURBEHIND
        {
            dwFlags = PInvoke.DWM_BB_ENABLE | PInvoke.DWM_BB_BLURREGION, fEnable = true, hRgnBlur = nothing,
        }).ThrowOnFailure();
        PInvoke.DeleteObject(nothing);
    }

    private void Place()
    {
        var window = _place.Window;
        if (((WINDOW_EX_STYLE)(uint)PInvoke.GetWindowLongPtr(_window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE) & WINDOW_EX_STYLE.WS_EX_TOPMOST) == 0)
        {
            // Newer versions of Windows 11 say yes to the first wish to stay on top, and do nothing. After this they listen.
            PInvoke.SetWindowPos(_window, HWND.HWND_NOTOPMOST, 0, 0, 0, 0,
                SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE);
        }

        PInvoke.SetWindowPos(_window, HWND.HWND_TOPMOST, (int)window.X, (int)window.Y, (int)window.Width, (int)window.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED);
        _cut = null;
        _recent.Clear();
        Cut();
        Jump();
        FitScale();
    }

    private void OnFrame(object? sender, object e)
    {
        var now = Stopwatch.GetTimestamp();
        var time = Stopwatch.GetElapsedTime(_lastFrame, now);
        _lastFrame = now;
        _width.Step(time);
        _height.Step(time);
        _top.Step(time);
        SetCorners();
        Cut();
        if (_width.IsAtRest && _height.IsAtRest && _top.IsAtRest && _recent.All(r => r.Pill == Pill))
        {
            CompositionTarget.Rendering -= OnFrame;
            _lastFrame = 0;
        }
    }

    /// <summary>
    /// Lets the compositor move one side to its target, so that it moves evenly also while the app is busy. It gets our
    /// own spring in steps, because its own one is slower than its settings say.
    /// </summary>
    private void Move(string side, Spring spring)
    {
        var steps = spring.Ahead(MovingStep);
        if (steps.Count < 2)
        {
            _moving.InsertScalar(side, (float)spring.Value);
            return;
        }

        var animation = _moving.Compositor.CreateScalarKeyFrameAnimation();
        var even = _moving.Compositor.CreateLinearEasingFunction();
        animation.Duration = MovingStep * (steps.Count - 1);
        for (var i = 0; i < steps.Count; i++)
        {
            animation.InsertKeyFrame((float)i / (steps.Count - 1), (float)steps[i], even);
        }

        _moving.StartAnimation(side, animation);
    }

    /// <summary>
    /// The compositor cannot animate corners. They change only while the pill is lower than a line of text, so setting
    /// them in every frame is exact enough.
    /// </summary>
    private void SetCorners()
    {
        foreach (var (clip, inside) in _rounded)
        {
            var round = new Vector2((float)Math.Max(0, Pill.Corner - inside));
            (clip.TopLeftRadius, clip.TopRightRadius, clip.BottomLeftRadius, clip.BottomRightRadius) = (round, round, round, round);
        }
    }

    private void Jump()
    {
        SetCorners();
        _moving.InsertScalar("Window", (float)(_place.Window.Width / Scale));
        _moving.InsertScalar("Width", (float)_width.Value);
        _moving.InsertScalar("Height", (float)_height.Value);
        _moving.InsertScalar("Top", (float)_top.Value);
    }

    private static Pill Larger(Pill a, Pill b)
    {
        var (top, bottom) = (Math.Min(a.Top, b.Top), Math.Max(a.Top + a.Height, b.Top + b.Height));
        return new(Math.Max(a.Width, b.Width), bottom - top, top);
    }

    private void Cut()
    {
        _recent.Enqueue((Stopwatch.GetTimestamp(), Pill));
        while (Stopwatch.GetElapsedTime(_recent.Peek().At) > DrawingDelay)
        {
            _recent.Dequeue();
        }

        var soon = new Pill(_width.After(DrawingAhead), _height.After(DrawingAhead), _top.After(DrawingAhead));
        var shape = _recent.Select(r => r.Pill).Aggregate(soon, Larger);
        var corner = _recent.Min(r => Math.Min(r.Pill.Corner, soon.Corner));
        var cut = _place.Cut(shape);
        if (cut == _cut)
        {
            return;
        }

        _cut = cut;
        var round = (int)Math.Ceiling(2 * ((corner * Scale) + 1));

        // Windows owns the region from here on, and leaves out its last row and column.
        var region = PInvoke.CreateRoundRectRgn((int)cut.X, (int)cut.Y, (int)cut.Right + 1, (int)cut.Bottom + 1, round, round);
        PInvoke.SetWindowRgn(_window, region, false);
    }

    private LRESULT OnMessage(HWND window, uint message, WPARAM wParam, LPARAM lParam, nuint id, nuint data)
    {
        switch (message)
        {
            case PInvoke.WM_STYLECHANGING when (int)(nuint)wParam == (int)WINDOW_LONG_PTR_INDEX.GWL_STYLE:
                // WinUI gives its windows a frame, whatever is asked for.
                var result = PInvoke.DefSubclassProc(window, message, wParam, lParam);
                unsafe
                {
                    ((STYLESTRUCT*)lParam.Value)->styleNew &= ~(uint)(WINDOW_STYLE.WS_CAPTION | WINDOW_STYLE.WS_THICKFRAME
                        | WINDOW_STYLE.WS_SYSMENU | WINDOW_STYLE.WS_MINIMIZEBOX | WINDOW_STYLE.WS_MAXIMIZEBOX);
                }

                return result;
            case PInvoke.WM_NCCALCSIZE:
                // The pill must lie where the region is cut, so the whole window is drawable.
                return default;
            case PInvoke.WM_ERASEBKGND:
                // Black without opacity: see-through.
                PInvoke.GetClientRect(window, out var all);
                unsafe
                {
                    PInvoke.FillRect((HDC)(nint)(nuint)wParam, &all, (HBRUSH)PInvoke.GetStockObject(GET_STOCK_OBJECT_FLAGS.BLACK_BRUSH).Value);
                }

                return new(1);
            case PInvoke.WM_DPICHANGED:
                // Windows proposes a size, and WinUI takes it. The island's size follows from its monitor.
                var scaled = PInvoke.DefSubclassProc(window, message, wParam, lParam);
                Safely.Do(() =>
                {
                    Place();
                    DisplayChanged?.Invoke();
                });
                return scaled;
            case PInvoke.WM_DISPLAYCHANGE:
                Safely.Do(() => DisplayChanged?.Invoke());
                return PInvoke.DefSubclassProc(window, message, wParam, lParam);
            case PInvoke.WM_MOUSEACTIVATE:
                return new((nint)PInvoke.MA_NOACTIVATE);
            default:
                return PInvoke.DefSubclassProc(window, message, wParam, lParam);
        }
    }
}
