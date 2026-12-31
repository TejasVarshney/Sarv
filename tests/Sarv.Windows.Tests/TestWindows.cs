using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Sarv.Core.Geometry;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Windows.Tests;

/// <summary>Small windows of our own that never take the focus, on a thread of their own that answers Windows.</summary>
internal sealed class TestWindows : IDisposable
{
    private readonly ConcurrentQueue<Action> _work = [];
    private readonly TaskCompletionSource<uint> _started = new();
    private readonly Thread _thread;
    private readonly List<HWND> _made = [];

    public TestWindows()
    {
        _thread = new Thread(Run) { IsBackground = true };
        _thread.Start();
        _started.Task.Wait();
    }

    public long Open(RectD at, string title = "Sarv test") => Do(() => Create("Static", title, WINDOW_STYLE.WS_POPUP | WINDOW_STYLE.WS_VISIBLE | WINDOW_STYLE.WS_BORDER, at, default));

    /// <param name="kind">Windows' own kinds, such as Button or Edit.</param>
    /// <param name="at">Counted from the window's corner.</param>
    public long Add(long window, string kind, string text, RectD at, uint style = 0) =>
        Do(() => Create(kind, text, WINDOW_STYLE.WS_CHILD | WINDOW_STYLE.WS_VISIBLE | (WINDOW_STYLE)style, at, (HWND)(nint)window));

    public void Move(long window, RectD to) => Do(() => PInvoke.SetWindowPos((HWND)(nint)window, default,
        (int)to.X, (int)to.Y, (int)to.Width, (int)to.Height, SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER));

    public void PutOnTop(long window) => Do(() => PInvoke.SetWindowPos((HWND)(nint)window, HWND.HWND_TOPMOST, 0, 0, 0, 0,
        SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE));

    /// <summary>Seen on the screen, but not in pictures of it, as the windows of some recorders and chat programs.</summary>
    public void LeaveOutOfPictures(long window) => Do(() => Assert.True(SetWindowDisplayAffinity((nint)window, 0x11)));

    /// <param name="alpha">From 0, which cannot be seen, to 255.</param>
    public void MakeSeeThrough(long window, byte alpha) => Do(() =>
    {
        const int extendedStyle = -20;
        const nint layered = 0x80000;
        SetWindowLongPtrW((nint)window, extendedStyle, GetWindowLongPtrW((nint)window, extendedStyle) | layered);
        Assert.True(SetLayeredWindowAttributes((nint)window, 0, alpha, 2));
    });

    /// <summary>As the drawings are.</summary>
    public void LetClicksThrough(long window) => Do(() =>
    {
        const int extendedStyle = -20;
        const nint transparent = 0x20;
        SetWindowLongPtrW((nint)window, extendedStyle, GetWindowLongPtrW((nint)window, extendedStyle) | transparent);
    });

    public void Hide(long window) => Do(() => PInvoke.SetWindowPos((HWND)(nint)window, default, 0, 0, 0, 0,
        SET_WINDOW_POS_FLAGS.SWP_HIDEWINDOW | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER));

    public void Close(long window) => Do(() => PInvoke.DestroyWindow((HWND)(nint)window));

    /// <summary>From now on the windows' thread answers nobody, as when a program hangs, until this is disposed.</summary>
    public IDisposable Hang()
    {
        var end = new ManualResetEventSlim();
        Post(() => end.Wait());
        Thread.Sleep(50);
        return new Hanging(end);
    }

    public void Dispose()
    {
        Do(() => _made.ForEach(w => PInvoke.DestroyWindow(w)));
        PInvoke.PostThreadMessage(_started.Task.Result, PInvoke.WM_QUIT, default, default);
        _thread.Join();
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(nint window, uint affinity);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLayeredWindowAttributes(nint window, uint colour, byte alpha, uint flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetWindowLongPtrW(nint window, int index);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint SetWindowLongPtrW(nint window, int index, nint value);

    private void Do(Action act) => Do(() =>
    {
        act();
        return 0;
    });

    private T Do<T>(Func<T> act)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() =>
        {
            try
            {
                done.SetResult(act());
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        });
        return done.Task.WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
    }

    private unsafe long Create(string kind, string text, WINDOW_STYLE style, RectD at, HWND parent)
    {
        var window = PInvoke.CreateWindowEx(
            parent.IsNull ? WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW : default,
            kind, text, style, (int)at.X, (int)at.Y, (int)at.Width, (int)at.Height, parent, null, null, null);
        Assert.False(window.IsNull);
        if (parent.IsNull)
        {
            _made.Add(window);
        }

        return (nint)window;
    }

    private void Run()
    {
        PInvoke.SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        PInvoke.PeekMessage(out _, default, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_NOREMOVE);
        _started.SetResult(PInvoke.GetCurrentThreadId());
        while (PInvoke.GetMessage(out var message, default, 0, 0) > 0)
        {
            while (_work.TryDequeue(out var act))
            {
                act();
            }

            PInvoke.DispatchMessage(message);
        }
    }

    private void Post(Action act)
    {
        // Any message wakes the thread.
        const uint nothing = 0;
        _work.Enqueue(act);
        PInvoke.PostThreadMessage(_started.Task.Result, nothing, default, default);
    }

    private sealed class Hanging(ManualResetEventSlim end) : IDisposable
    {
        public void Dispose() => end.Set();
    }
}
