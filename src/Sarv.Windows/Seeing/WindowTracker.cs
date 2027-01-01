using System.Diagnostics;
using Microsoft.Win32.SafeHandles;
using Sarv.Core.Geometry;
using Sarv.Core.Seeing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Windows.Seeing;

/// <summary>Reads the windows from Windows each time it is asked, and tells when to ask again.</summary>
public sealed class WindowTracker : IWindowTracker
{
    private static readonly TimeSpan BetweenChanges = TimeSpan.FromMilliseconds(8);

    private readonly uint _ourProcess;
    private readonly AutoResetEvent _somethingChanged = new(false);

    /// <summary>Windows calls it for as long as it watches, so it must not be collected.</summary>
    private readonly WINEVENTPROC _onEvent;
    private uint _watchingThread;
    private volatile bool _disposed;

    public WindowTracker()
        : this(Environment.ProcessId)
    {
    }

    /// <param name="ourProcess">Whose windows never count.</param>
    internal WindowTracker(int ourProcess)
    {
        _ourProcess = (uint)ourProcess;
        _onEvent = OnEvent;
        using var watching = new ManualResetEventSlim();
        new Thread(() => Watch(watching)) { IsBackground = true, Name = "Sarv windows" }.Start();
        new Thread(Tell) { IsBackground = true, Name = "Sarv window changes" }.Start();
        watching.Wait();
    }

    /// <remarks>It comes on a thread of its own. While a handler runs, the next one waits.</remarks>
    public event Action? Changed;

    public IReadOnlyList<WindowPlace> All() => Look().All;

    public long? WindowAt(Pt point) => Look().WindowAt(point);

    public double VisibleShare(long windowId, RectD area) => Look().VisibleShare(windowId, area);

    /// <summary>
    /// What our own windows cover now in a picture of the screen, without the drawings. Those that are left out of pictures
    /// cover nothing there. <see cref="Changed"/> does not tell when they move.
    /// </summary>
    public IReadOnlyList<RectD> Ours() => Look().Ours;

    public bool IsUnderOurs(long windowId, RectD area) => Look().IsUnderOurs(windowId, area);

    /// <summary>One look at all windows, for asking several things about the same moment.</summary>
    internal WindowOrder Look() => new(List(_ourProcess));

    /// <inheritdoc cref="WindowOrder.HasOthersOver"/>
    public static bool HasOthersOver(nint window, RectD area) => new WindowOrder(List((uint)Environment.ProcessId)).HasOthersOver(window, area);

    public WindowPlace? Where(long windowId)
    {
        var window = (HWND)(nint)windowId;
        return PInvoke.IsWindow(window) && BoundsOf(window) is { } bounds
            ? new(windowId, bounds, PInvoke.IsIconic(window) || !PInvoke.IsWindowVisible(window) || IsCloaked(window))
            : null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        PInvoke.PostThreadMessage(_watchingThread, PInvoke.WM_QUIT, default, default);
        _somethingChanged.Set();
    }

    private static unsafe bool IsCloaked(HWND window)
    {
        uint cloaked = 0;
        return PInvoke.DwmGetWindowAttribute(window, DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(uint)).Succeeded && cloaked != 0;
    }

    /// <summary>Without the invisible border that Windows keeps around windows for resizing. Null when it was closed.</summary>
    private static unsafe RectD? BoundsOf(HWND window)
    {
        RECT r;
        return PInvoke.DwmGetWindowAttribute(window, DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, &r, (uint)sizeof(RECT)).Succeeded
            ? new(r.left, r.top, r.right - r.left, r.bottom - r.top)
            : null;
    }

    private static unsafe bool IsDesktop(HWND window)
    {
        var name = stackalloc char[16];
        var length = PInvoke.GetClassName(window, name, 16);
        return new ReadOnlySpan<char>(name, length) is "Progman" or "WorkerW";
    }

    /// <summary>Clicks and looks go through it: it says so itself, or is fully transparent.</summary>
    private static unsafe bool IsClickThrough(HWND window)
    {
        var style = (WINDOW_EX_STYLE)PInvoke.GetWindowLong(window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        if (style.HasFlag(WINDOW_EX_STYLE.WS_EX_TRANSPARENT))
        {
            return true;
        }

        byte alpha;
        LAYERED_WINDOW_ATTRIBUTES_FLAGS known;
        return style.HasFlag(WINDOW_EX_STYLE.WS_EX_LAYERED)
            && PInvoke.GetLayeredWindowAttributes(window, null, &alpha, &known)
            && known.HasFlag(LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA) && alpha == 0;
    }

    /// <summary>
    /// A picture of the screen may show what is below this window: it is left out of pictures, as some recorders and chat
    /// programs are, or parts of it can be seen through.
    /// </summary>
    internal static unsafe bool MayShowBelow(long id)
    {
        var window = (HWND)(nint)id;
        if (IsLeftOutOfPictures(window))
        {
            return true;
        }

        if (!((WINDOW_EX_STYLE)PInvoke.GetWindowLong(window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE)).HasFlag(WINDOW_EX_STYLE.WS_EX_LAYERED))
        {
            return false;
        }

        // Windows does not tell for those that bring a transparency for each pixel.
        byte alpha;
        LAYERED_WINDOW_ATTRIBUTES_FLAGS known;
        return !PInvoke.GetLayeredWindowAttributes(window, null, &alpha, &known)
            || known.HasFlag(LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_COLORKEY)
            || (known.HasFlag(LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA) && alpha < 255);
    }

    private static unsafe bool IsLeftOutOfPictures(HWND window)
    {
        uint affinity;
        return PInvoke.GetWindowDisplayAffinity(window, &affinity) && affinity == (uint)WINDOW_DISPLAY_AFFINITY.WDA_EXCLUDEFROMCAPTURE;
    }

    private static unsafe bool IsOurs(HWND window, uint ourProcess)
    {
        uint process = 0;
        _ = PInvoke.GetWindowThreadProcessId(window, &process);
        return process == ourProcess;
    }

    private static List<ListedWindow> List(uint ourProcess)
    {
        var windows = new List<ListedWindow>();
        PInvoke.EnumWindows((window, _) =>
        {
            if (PInvoke.IsWindowVisible(window) && !IsDesktop(window) && BoundsOf(window) is { Width: > 0, Height: > 0 } bounds)
            {
                var isOurs = IsOurs(window, ourProcess);
                windows.Add(new((nint)window, bounds)
                {
                    IsOurs = isOurs,
                    IsLeftOutOfPictures = isOurs && IsLeftOutOfPictures(window),
                    HidesBelow = isOurs && !MayShowBelow((nint)window),
                    IsClickThrough = IsClickThrough(window),
                    IsCloaked = IsCloaked(window),
                    IsMinimised = PInvoke.IsIconic(window),
                });
            }

            return true;
        }, default);
        return windows;
    }

    private void Watch(ManualResetEventSlim watching)
    {
        // This makes Windows create the thread's message queue, so that the message to stop always arrives.
        PInvoke.PeekMessage(out _, default, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_NOREMOVE);
        _watchingThread = PInvoke.GetCurrentThreadId();
        var hooks = new[]
            {
                (PInvoke.EVENT_SYSTEM_FOREGROUND, PInvoke.EVENT_SYSTEM_FOREGROUND),
                (PInvoke.EVENT_SYSTEM_MINIMIZESTART, PInvoke.EVENT_SYSTEM_MINIMIZEEND),
                (PInvoke.EVENT_OBJECT_DESTROY, PInvoke.EVENT_OBJECT_REORDER),
                (PInvoke.EVENT_OBJECT_LOCATIONCHANGE, PInvoke.EVENT_OBJECT_LOCATIONCHANGE),
                (PInvoke.EVENT_OBJECT_CLOAKED, PInvoke.EVENT_OBJECT_UNCLOAKED),
            }
            .Select(events => PInvoke.SetWinEventHook(events.Item1, events.Item2, null, _onEvent, 0, 0, PInvoke.WINEVENT_OUTOFCONTEXT))
            .ToList();
        watching.Set();
        while (PInvoke.GetMessage(out var message, default, 0, 0) > 0)
        {
            PInvoke.DispatchMessage(message);
        }

        hooks.ForEach(h => h.Dispose());
    }

    /// <summary>Also told about every caret, scroll bar and pointer move, so it looks at whole windows only.</summary>
    private void OnEvent(HWINEVENTHOOK hook, uint what, HWND window, int part, int child, uint thread, uint time)
    {
        var isOrder = what == PInvoke.EVENT_OBJECT_REORDER && window == PInvoke.GetDesktopWindow();
        var isWindow = part == (int)OBJECT_IDENTIFIER.OBJID_WINDOW && child == 0 && !window.IsNull
            && (what == PInvoke.EVENT_OBJECT_DESTROY || PInvoke.GetAncestor(window, GET_ANCESTOR_FLAGS.GA_ROOT) == window);
        if ((isOrder || isWindow) && !(isWindow && IsOurs(window, _ourProcess)))
        {
            _somethingChanged.Set();
        }
    }

    /// <summary>What changes while it waits is told afterwards, so the last change of a move is never lost.</summary>
    private void Tell()
    {
        using var timer = new HighResolutionTimer();
        while (true)
        {
            _somethingChanged.WaitOne();
            if (_disposed)
            {
                return;
            }

            var from = Stopwatch.GetTimestamp();
            Changed?.Invoke();
            timer.Wait(BetweenChanges - Stopwatch.GetElapsedTime(from));
        }
    }

    /// <summary>Thread.Sleep can take 16 ms for 8, which would make drawings trail behind a moving window.</summary>
    private sealed unsafe class HighResolutionTimer : IDisposable
    {
        private const uint AllAccess = 0x1F0003;

        private readonly SafeFileHandle _handle =
            PInvoke.CreateWaitableTimerEx(null, default, PInvoke.CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, AllAccess);

        public void Wait(TimeSpan length)
        {
            var due = -length.Ticks;
            if (due >= 0)
            {
                return;
            }

            if (_handle.IsInvalid || !PInvoke.SetWaitableTimer(_handle, due, 0, null, null, false))
            {
                Thread.Sleep(length);
                return;
            }

            using var done = new AutoResetEvent(false) { SafeWaitHandle = new(_handle.DangerousGetHandle(), false) };
            done.WaitOne();
        }

        public void Dispose() => _handle.Dispose();
    }
}
