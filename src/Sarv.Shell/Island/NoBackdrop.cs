using System.Runtime.InteropServices;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Sarv.Shell.Island;

/// <summary>Leaves the window see-through where nothing is drawn.</summary>
internal sealed partial class NoBackdrop : SystemBackdrop
{
    private static global::Windows.UI.Composition.Compositor? _compositor;
    private static nint _queue;

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop target, XamlRoot root)
    {
        base.OnTargetConnected(target, root);
        target.SystemBackdrop = Compositor().CreateColorBrush(Color.FromArgb(0, 0, 0, 0));
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop target)
    {
        base.OnTargetDisconnected(target);
        target.SystemBackdrop = null;
    }

    /// <summary>Windows' own compositor, not WinUI's. It needs a queue of Windows' own on this thread.</summary>
    private static global::Windows.UI.Composition.Compositor Compositor()
    {
        if (_compositor is null)
        {
            if (global::Windows.System.DispatcherQueue.GetForCurrentThread() is null)
            {
                const int currentThread = 2;
                Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new() { Size = 12, ThreadType = currentThread }, out _queue));
            }

            _compositor = new();
        }

        return _compositor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct QueueOptions
    {
        public int Size, ThreadType, ApartmentType;
    }

    [DllImport("CoreMessaging.dll")]
    private static extern int CreateDispatcherQueueController(QueueOptions options, out nint controller);
}
