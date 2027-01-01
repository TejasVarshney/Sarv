using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Ink;
using Sarv.Windows;
using Sarv.Windows.Seeing;
using Vortice.DXGI;
using Windows.System;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Sarv.Board;

/// <summary>
/// A window without any frame that covers a whole monitor, but lets other windows come above it. It is made once and
/// then only hidden, because making it takes longer than a student should wait.
/// </summary>
internal sealed partial class BlackboardWindow : Window, IBoardWindow, IPanel
{
    /// <summary>Two strokes of chalk, a little uneven.</summary>
    private const string Cross =
        "<Geometry xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>M 1,1.6 C 5.2,5.4 10.4,10 15.6,15.2 M 15,0.8 C 10.6,5.4 5.6,10.2 1.4,15.8</Geometry>";

    private readonly HWND _window;
    private readonly SUBCLASSPROC _onMessage;
    private readonly BoardSurface _surface;
    private readonly SwapChainPanel _panel = new();
    private readonly ContentControl _sheet = new()
    {
        IsTabStop = true, UseSystemFocusVisuals = false,
        HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
    };

    private readonly ChalkBrushes _brushes = new();
    private readonly BoardPaper _paper;
    private readonly BoardToolbar _toolbar;
    private readonly ToolbarRest _rest = new(TimeProvider.System);
    private readonly BoardListPanel _list;
    private readonly BoardExportPanel _export;
    private readonly Grid _everything;
    private readonly TaskCompletionSource _loaded = new();
    private readonly UISettings _windows = new();
    private BoardTools? _hand;
    private string? _said;
    private global::Windows.Foundation.Point _pointer;
    private HWND _before;
    private bool _isShown;
    private bool _mayClose;
    private bool _asksForFront = true;
    private double _scale = 1;
    private double _opacity = -1;

    public BlackboardWindow(BoardWords words)
    {
        Title = words.Title;
        _window = (HWND)WinRT.Interop.WindowNative.GetWindowHandle(this);
        _onMessage = OnMessage;
        PrepareWindow();

        _paper = new(words, _brushes);
        _paper.TextBoxChanged += TakeKeyboard;
        _paper.Pressed += TakeKeyboard;
        _toolbar = new(words, _brushes);
        _toolbar.PenAsked += () => _hand!.Tool = _hand.Tool == BoardTool.Pen ? BoardTool.Select : BoardTool.Pen;
        _toolbar.UndoAsked += () => _hand!.Undo();
        _toolbar.NewAsked += () => NewAsked?.Invoke();
        _toolbar.ListAsked += () => ListAsked?.Invoke();
        _toolbar.KeepScreenAsked += () => KeepScreenAsked?.Invoke();
        _toolbar.PointerEntered += (_, _) => FollowUse(isOnToolbar: true);
        _toolbar.PointerExited += (_, _) => FollowUse(isOnToolbar: false);
        _rest.Changed += () => DispatcherQueue.TryEnqueue(() => _toolbar.StepBack(_rest.IsAway, HasMotion));
        _list = new(words, _brushes);
        _list.LeaveAsked += () => ListAsked?.Invoke();
        _list.MoreAsked += () => MoreAsked?.Invoke();
        _list.Chosen += chosen => Chosen?.Invoke(chosen);

        _toolbar.ExportAsked += () => ExportAsked?.Invoke();
        _export = new(words, _brushes);
        _export.LeaveAsked += () => ExportAsked?.Invoke();
        _export.Chosen += kind => ExportChosen?.Invoke(kind);

        // A panel lies over the writing, but both ways out of it stay in reach.
        _everything = new() { Background = _brushes.Board, Children = { _panel, _paper, _list, _export, CloseButton(words.Close), _toolbar } };
        _sheet.Content = _everything;
        AutomationProperties.SetName(_sheet, words.Title);
        Content = _sheet;
        ListenToKeys();
        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated)
            {
                _hand?.LetGoOfKeys();
            }
        };
        _panel.CompositionScaleChanged += (_, _) => FitScale();
        _panel.Loaded += (_, _) =>
        {
            FitScale();
            _loaded.TrySetResult();
        };
        AppWindow.Closing += (_, e) =>
        {
            // Such as with Alt+F4. The window itself is needed again.
            e.Cancel = !_mayClose;
            CloseAsked?.Invoke();
        };
        _surface = new(this);
    }

    public event Action? MonitorChanged;

    public event Action? CloseAsked;

    public event Action? ListAsked;

    public event Action? MoreAsked;

    public event Action<KeptBoard>? Chosen;

    public event Action? KeepScreenAsked;

    public event Action? NewAsked;

    public event Action? ExportAsked;

    public event Action<ExportKind>? ExportChosen;

    public nint Handle => _window;

    public bool OwnsEscape
    {
        get
        {
            var front = PInvoke.GetForegroundWindow();
            if (front.IsNull || front == _window || !PInvoke.IsWindowVisible(front) || front == PInvoke.GetShellWindow())
            {
                return true;
            }

            // From the top down. Windows' own, such as the start menu, are not among them: they lie above all others.
            var (hasSeenBoard, isBelow) = (false, false);
            PInvoke.EnumWindows((window, _) =>
            {
                hasSeenBoard |= window == _window;
                isBelow = hasSeenBoard && window == front;
                return window != front;
            }, default);
            return PInvoke.GetWindowRect(front, out var r) && Hides(Monitor.Bounds, new(r.left, r.top, r.right - r.left, r.bottom - r.top), !isBelow);
        }
    }

    public bool IsUnderOthers => WindowTracker.HasOthersOver(_window, Monitor.Bounds);

    public bool IsComposing => _paper.IsComposing && PInvoke.GetForegroundWindow() == _window;

    public MonitorInfo Monitor { get; private set; } = new("", default, 1, true);

    public IBoardSurface Surface => _surface;

    public bool HasMotion => _windows.AnimationsEnabled;

    public Chalk Chalk
    {
        set
        {
            _brushes.Chalk = value;

            // For what WinUI draws by itself, such as scroll bars.
            _everything.RequestedTheme = _brushes.IsDark ? ElementTheme.Dark : ElementTheme.Light;
        }
    }

    public bool CanKeepScreen
    {
        set => _toolbar.CanKeepScreen = value;
    }

    public bool CanExport
    {
        set => _toolbar.CanExport = value;
    }

    public bool AsksHowToExport
    {
        set
        {
            if (_export.IsThere != value)
            {
                _export.Show(value, HasMotion);
                FollowPanels();
            }
        }
    }

    public BoardList? List
    {
        set
        {
            var wasThere = _list.IsThere;
            _list.Show(value, HasMotion);
            if (_list.IsThere != wasThere)
            {
                FollowPanels();
            }
        }
    }

    public BoardTools Tools
    {
        set
        {
            _hand?.Changed -= FollowHand;
            _hand = value;
            value.Changed += FollowHand;
            _paper.Tools = value;
            FollowHand();
        }
    }

    public bool TeacherWrites
    {
        set => _rest.TeacherWrites = value;
    }

    public bool AsksForFront
    {
        set
        {
            _asksForFront = value;
            var more = PInvoke.GetWindowLongPtr(_window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
            var never = (nint)(uint)WINDOW_EX_STYLE.WS_EX_NOACTIVATE;
            PInvoke.SetWindowLongPtr(_window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, value ? more & ~never : more | never);
        }
    }

    double IPanel.Scale => Volatile.Read(ref _scale);

    public async Task GetReadyAsync(MonitorInfo monitor)
    {
        if (_isShown)
        {
            return;
        }

        // WinUI makes the contents only when the window is shown. It is see-through, and below all others.
        Monitor = monitor;
        AppWindow.IsShownInSwitchers = false;
        Place(HWND.HWND_BOTTOM);
        PInvoke.ShowWindow(_window, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);
        await _loaded.Task;
        await NextFrameAsync();
        if (!_isShown)
        {
            PInvoke.ShowWindow(_window, SHOW_WINDOW_CMD.SW_HIDE);
        }
    }

    public async Task ShowAsync(MonitorInfo monitor)
    {
        if (!_isShown)
        {
            _before = PInvoke.GetForegroundWindow();
            _isShown = true;
        }

        Monitor = monitor;
        AppWindow.IsShownInSwitchers = true;
        PlaceOnTop();
        PInvoke.ShowWindow(_window, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);

        if (_asksForFront)
        {
            TakeFront();
        }

        Place(HWND.HWND_NOTOPMOST);
        _rest.Stir();
        await _loaded.Task;
        TakeKeyboard();
    }

    public void ComeToFront()
    {
        if (!_isShown || (_asksForFront && PInvoke.GetForegroundWindow() == _window))
        {
            // There already, and the student may have the keyboard on a button.
            return;
        }

        PlaceOnTop();
        if (_asksForFront)
        {
            TakeFront();
        }

        Place(HWND.HWND_NOTOPMOST);
        TakeKeyboard();
    }

    public void Hide()
    {
        if (!_isShown)
        {
            return;
        }

        // Only while the front is ours to give. The student may have gone elsewhere.
        if (PInvoke.GetForegroundWindow() == _window && PInvoke.IsWindow(_before) && PInvoke.IsWindowVisible(_before))
        {
            GiveFrontBack();
        }

        PInvoke.ShowWindow(_window, SHOW_WINDOW_CMD.SW_HIDE);
        ((IPanel)this).SetOpacity(0);
        (_isShown, _before) = (false, default);
    }

    public void Dispose()
    {
        _mayClose = true;
        _rest.Dispose();
        Hide();
        Close();
    }

    void IPanel.Attach(IDXGISwapChain1 swapChain)
    {
        // The surface may let go of it before this thread comes to it.
        var pointer = swapChain.NativePointer;
        Marshal.AddRef(pointer);
        if (!DispatcherQueue.TryEnqueue(() =>
        {
            try
            {
                SetSwapChain(pointer);
            }
            catch (Exception e) when (e is COMException or InvalidCastException)
            {
                // The card was lost meanwhile. The surface hears of that too, and brings another swap chain.
                Trace.TraceWarning($"The blackboard could not take its picture: {e.Message}");
            }
            finally
            {
                Marshal.Release(pointer);
            }
        }))
        {
            Marshal.Release(pointer);
        }
    }

    void IPanel.Detach() => DispatcherQueue.TryEnqueue(() =>
    {
        try
        {
            SetSwapChain(0);
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            Trace.TraceWarning($"The blackboard could not let go of its picture: {e.Message}");
        }
    });

    void IPanel.SetOpacity(double opacity)
    {
        if (Interlocked.Exchange(ref _opacity, opacity) != opacity)
        {
            PInvoke.SetLayeredWindowAttributes(_window, default, (byte)Math.Round(opacity * 255), LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);
        }
    }

    /// <summary>
    /// The student asked for the board, so what they type now is for it. Windows may refuse all the same, and then it is at
    /// least above the others.
    /// </summary>
    private void TakeFront()
    {
        PInvoke.SetForegroundWindow(_window);
        var front = PInvoke.GetForegroundWindow();
        if (front != _window && !front.IsNull)
        {
            PutInFront(_window, front);
        }
    }

    private void GiveFrontBack()
    {
        // Not the plain way first: when Windows refuses that, the button in the taskbar goes on asking for attention.
        if (!PutInFront(_before, _before))
        {
            PInvoke.SetForegroundWindow(_before);
        }
    }

    /// <summary>Windows listens to those who share the keyboard with the window that has the front, or is to get it.</summary>
    /// <returns>Whether it could be shared.</returns>
    private static bool PutInFront(HWND window, HWND sharer)
    {
        // One that hangs would hold us up too.
        var (ours, theirs) = (PInvoke.GetCurrentThreadId(), PInvoke.GetWindowThreadProcessId(sharer, out _));
        if (theirs == 0 || theirs == ours || PInvoke.IsHungAppWindow(sharer) || !PInvoke.AttachThreadInput(ours, theirs, true))
        {
            return false;
        }

        try
        {
            PInvoke.SetForegroundWindow(window);
            PInvoke.BringWindowToTop(window);
            return true;
        }
        finally
        {
            PInvoke.AttachThreadInput(ours, theirs, false);
        }
    }

    /// <summary>
    /// Whether the board lies over the window that has the keyboard. Windows does not always give a new window the front, and
    /// then the one the student asked from still has it, although they see only the board.
    /// </summary>
    internal static bool Hides(RectD board, RectD front, bool isAbove)
    {
        // A maximised window reaches a little past the edges of its monitor.
        const double beyond = 16;
        return !isAbove && board.Inflate(beyond).Intersect(front) == front;
    }

    private static Task NextFrameAsync()
    {
        var drawn = new TaskCompletionSource();
        var frames = 0;
        CompositionTarget.Rendering += OnFrame;
        return drawn.Task;

        void OnFrame(object? sender, object e)
        {
            if (++frames == 3)
            {
                CompositionTarget.Rendering -= OnFrame;
                drawn.SetResult();
            }
        }
    }

    private static bool IsDown(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    /// <summary>What a screen reader says of a block.</summary>
    private static string WordsOf(ScriptCommand content) => content switch
    {
        BoardText text => text.Text,
        Definition definition => $"{definition.Term}: {definition.Meaning}",
        Steps steps => string.Join(". ", steps.Items),
        Formula formula => string.Join(". ", new[] { formula.Latex, formula.Note }.OfType<string>()),
        Table table => string.Join(", ", table.Rows.Prepend(table.Columns).SelectMany(r => r)),
        Core.Script.Picture picture => picture.Caption,
        Sketch sketch => string.Join(", ", sketch.Commands.Select(c => c switch { WrittenText t => t.Text, PointedLabel l => l.Text, _ => null }).OfType<string>()),
        _ => "",
    };

    /// <summary>
    /// The keys are for the text box, else for a panel, else for the board. With none of them the close button would have
    /// them, and the space bar would close the board.
    /// </summary>
    private void TakeKeyboard()
    {
        if (_asksForFront)
        {
            (_paper.TextBox ?? (Panel is { } panel ? panel.Entries : _sheet)).Focus(FocusState.Programmatic);
        }
    }

    /// <summary>The one that lies over the board. There is never more than one.</summary>
    private BoardPanel? Panel => _list.IsThere ? _list : _export.IsThere ? _export : null;

    private void FollowUse(bool isOnToolbar) => _rest.IsUsed = isOnToolbar || Panel is not null;

    private void FollowPanels()
    {
        FollowUse(isOnToolbar: false);
        TakeKeyboard();
    }

    private void FollowHand()
    {
        _toolbar.Show(_hand!.Tool == BoardTool.Pen, _hand.CanUndo);
        if (_said == _hand.Chosen)
        {
            return;
        }

        // The frame round it is drawn, and a screen reader cannot see it.
        _said = _hand.Chosen;
        if (_hand.ChosenContent is { } content && (FrameworkElementAutomationPeer.FromElement(_sheet) ?? FrameworkElementAutomationPeer.CreatePeerForElement(_sheet)) is { } peer)
        {
            peer.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.ImportantMostRecent, WordsOf(content), "chosen");
        }
    }

    private void ListenToKeys()
    {
        _sheet.PreviewKeyDown += (_, _) => _rest.Stir();
        _sheet.KeyDown += (_, e) => e.Handled = e.Handled || OnKey(e);
        _sheet.KeyUp += (_, e) => _hand?.KeyUp(e.Key);
        _everything.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler((_, e) =>
        {
            // WinUI tells of a movement also when something below a resting pointer changes.
            var at = e.GetCurrentPoint(_everything).Position;
            if (at != _pointer)
            {
                _pointer = at;
                _rest.Stir();
            }
        }), true);
        _everything.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => _rest.Stir()), true);
        _everything.AddHandler(UIElement.PointerWheelChangedEvent, new PointerEventHandler((_, _) => _rest.Stir()), true);
    }

    /// <returns>Whether the key meant something for the board.</returns>
    private bool OnKey(KeyRoutedEventArgs e)
    {
        var with = (IsDown(VirtualKey.Control) ? VirtualKeyModifiers.Control : 0) | (IsDown(VirtualKey.Shift) ? VirtualKeyModifiers.Shift : 0)
            | (IsDown(VirtualKey.Menu) ? VirtualKeyModifiers.Menu : 0);
        var isLetter = e.Key is >= VirtualKey.A and <= VirtualKey.Z;
        if (_hand is not { Text: null } hand || with.HasFlag(VirtualKeyModifiers.Menu) || (isLetter && e.Key != VirtualKey.Z && e.KeyStatus.WasKeyDown))
        {
            return false;
        }

        if (Panel is { } panel)
        {
            return e.Key == (panel == _list ? VirtualKey.B : VirtualKey.E) && with == 0 && _toolbar.Press(e.Key, false);
        }

        if (e.Key is VirtualKey.Tab or VirtualKey.Enter && !ReferenceEquals(e.OriginalSource, _sheet))
        {
            // On the buttons they do what they do everywhere.
            return false;
        }

        return hand.Key(e.Key, with) || (with is 0 or VirtualKeyModifiers.Control && _toolbar.Press(e.Key, with != 0));
    }

    private Button CloseButton(string name)
    {
        var button = new Button
        {
            Width = 44, Height = 44, Margin = new(0, 14, 14, 0), Padding = default, CornerRadius = new(22), BorderThickness = default,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            FocusVisualPrimaryBrush = _brushes.Writing, FocusVisualSecondaryBrush = _brushes.Board,
            Content = new Path
            {
                Data = (Geometry)XamlReader.Load(Cross), Stroke = _brushes.Writing, StrokeThickness = 2.4, Width = 17, Height = 17,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            },
        };

        // In a closer view, writing can lie below it. Without a ground of its own, the cross would look like one of the letters.
        _brushes.Dress(button, _brushes.Raised);

        AutomationProperties.SetName(button, name);
        AutomationProperties.SetAcceleratorKey(button, "Esc");
        ToolTipService.SetToolTip(button, $"{name} (Esc)");
        button.AllowFocusOnInteraction = false;
        button.Click += (_, _) => CloseAsked?.Invoke();
        return button;
    }

    private unsafe void PrepareWindow()
    {
        PInvoke.SetWindowSubclass(_window, _onMessage, 1, 0);
        var presenter = OverlappedPresenter.Create();
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsResizable = false;
        AppWindow.SetPresenter(presenter);
        PInvoke.SetWindowLongPtr(_window, WINDOW_LONG_PTR_INDEX.GWL_STYLE, unchecked((nint)(uint)WINDOW_STYLE.WS_POPUP));

        // Windows mixes the finished picture of the window with what is below, so the whole board fades in one piece.
        var more = PInvoke.GetWindowLongPtr(_window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        PInvoke.SetWindowLongPtr(_window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, more | (nint)(uint)WINDOW_EX_STYLE.WS_EX_LAYERED);
        ((IPanel)this).SetOpacity(0);

        // No round corners, no edge, and none of Windows' own movements beside ours.
        var (square, noEdge, isOff) = (DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_DONOTROUND, PInvoke.DWMWA_COLOR_NONE, 1);
        PInvoke.DwmSetWindowAttribute(_window, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &square, sizeof(int));
        PInvoke.DwmSetWindowAttribute(_window, DWMWINDOWATTRIBUTE.DWMWA_BORDER_COLOR, &noEdge, sizeof(uint));
        PInvoke.DwmSetWindowAttribute(_window, DWMWINDOWATTRIBUTE.DWMWA_TRANSITIONS_FORCEDISABLED, &isOff, sizeof(int));
    }

    /// <summary>Newer versions of Windows 11 say yes to the first wish to be on top, and do nothing. After the other one they listen.</summary>
    private void PlaceOnTop()
    {
        Place(HWND.HWND_NOTOPMOST);
        Place(HWND.HWND_TOPMOST);
    }

    private void Place(HWND after)
    {
        var place = Monitor.Bounds;
        if (!PInvoke.SetWindowPos(_window, after, (int)place.X, (int)place.Y, (int)place.Width, (int)place.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows did not let the blackboard cover the monitor.");
        }
    }

    private void FitScale()
    {
        if (Volatile.Read(ref _scale) != _panel.CompositionScaleX)
        {
            Volatile.Write(ref _scale, _panel.CompositionScaleX);
            MonitorChanged?.Invoke();
        }
    }

    /// <summary>Covers the same monitor as it is now, or the main one when it was unplugged.</summary>
    private void FollowMonitor()
    {
        var all = Monitors.All();
        if (!_isShown || (all.FirstOrDefault(m => m.DeviceName == Monitor.DeviceName) ?? all.FirstOrDefault(m => m.IsPrimary)) is not { } now)
        {
            return;
        }

        Monitor = now;
        var place = now.Bounds;
        PInvoke.SetWindowPos(_window, default, (int)place.X, (int)place.Y, (int)place.Width, (int)place.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER);
        MonitorChanged?.Invoke();
    }

    /// <summary>C#'s own types for WinUI leave this out: ISwapChainPanelNative, whose first method after IUnknown's three is SetSwapChain.</summary>
    private unsafe void SetSwapChain(nint swapChain)
    {
        var id = new Guid("63aad0b8-7c24-40ff-85a8-640d944cc325");
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(((WinRT.IWinRTObject)_panel).NativeObject.ThisPtr, in id, out var native));
        try
        {
            var methods = *(nint**)native;
            Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint, int>)methods[3])(native, swapChain));
        }
        finally
        {
            Marshal.Release(native);
        }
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
                        | WINDOW_STYLE.WS_MINIMIZEBOX | WINDOW_STYLE.WS_MAXIMIZEBOX);
                }

                return result;
            case PInvoke.WM_NCCALCSIZE:
                // All of the window is board.
                return default;
            case PInvoke.WM_DPICHANGED:
            case PInvoke.WM_DISPLAYCHANGE:
                // Windows proposes a size, and WinUI takes it. After that, it gets the one of the monitor.
                var changed = PInvoke.DefSubclassProc(window, message, wParam, lParam);
                DispatcherQueue.TryEnqueue(FollowMonitor);
                return changed;
            default:
                return PInvoke.DefSubclassProc(window, message, wParam, lParam);
        }
    }
}
