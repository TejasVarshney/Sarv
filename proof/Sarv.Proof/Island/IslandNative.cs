using System.Runtime.InteropServices;

namespace Sarv.Proof.Island;

/// <summary>What the island's proof needs from Windows beyond the list the other proofs share.</summary>
internal static class IslandNative
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct GuiThreadInfo
    {
        public int Size, Flags;
        public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public Rect CaretPlace;
    }

    [DllImport("user32.dll")]
    public static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);

    [DllImport("user32.dll")]
    public static extern nint SetFocus(nint window);

    [DllImport("user32.dll")]
    public static extern bool AllowSetForegroundWindow(int process);

    [DllImport("user32.dll")]
    public static extern int FillRect(nint dc, in Rect area, nint brush);

    [DllImport("user32.dll")]
    public static extern bool InvalidateRect(nint window, nint area, bool erase);

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    public static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);

    /// <summary>What a window answers when Windows asks whether a click on it should bring it to the front.</summary>
    public static bool StaysBehindWhenClicked(nint under, nint top)
    {
        const uint mouseActivate = 0x21;
        const int onContent = 1, leftDown = 0x201, noActivate = 3;
        return SendMessage(under, mouseActivate, top, onContent | (leftDown << 16)) == noActivate;
    }

    [DllImport("gdi32.dll")]
    public static extern nint CreateSolidBrush(uint bgr);

    /// <summary>Which window has the keyboard, in the program that is in front.</summary>
    public static nint Focus()
    {
        var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
        return GetGUIThreadInfo(0, ref info) ? info.Focus : 0;
    }
}
