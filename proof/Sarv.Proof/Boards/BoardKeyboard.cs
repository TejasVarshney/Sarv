using Sarv.Proof.Island;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Sarv.Proof.Boards;

/// <summary>Looks at who has the front and the keyboard, before the board opens, while it is open and after it.</summary>
internal sealed class BoardKeyboard
{
    private readonly BackWindow.Remote _back;
    private readonly bool _isOurs;

    /// <param name="back">It gets the front and the keyboard, so that the board takes them from nobody else.</param>
    public BoardKeyboard(BackWindow.Remote back)
    {
        _back = back;
        _isOurs = back.Ask("take-front") == "yes" && PInvoke.GetForegroundWindow() == (HWND)back.Handle;
        if (!_isOurs)
        {
            Report.Info("keyboard", $"NOT RUN: {back.Ask("taker")} keeps the front, and Windows gives it to no window of ours.");
        }
    }

    public void CheckOpen(Report report, nint board)
    {
        if (_isOurs)
        {
            // The focus goes to a window inside the one of the board.
            var hasFocus = PInvoke.GetAncestor((HWND)IslandNative.Focus(), GET_ANCESTOR_FLAGS.GA_ROOT) == (HWND)board;
            var hasFront = PInvoke.GetForegroundWindow() == (HWND)board;
            report.Check("keyboard", board != 0 && hasFront && hasFocus, $"the open board has the front: {hasFront}, and the keyboard: {hasFocus}");
        }
    }

    public void CheckClosed(Report report)
    {
        if (_isOurs)
        {
            var (hasFront, hasFocus) = (PInvoke.GetForegroundWindow() == (HWND)_back.Handle, IslandNative.Focus() == _back.Edit);
            report.Check("keyboard-back", hasFront && hasFocus, $"after closing, the window from before has the front: {hasFront}, and its text box the keyboard: {hasFocus}");
        }
    }
}
