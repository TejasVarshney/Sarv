using Sarv.Core.Boards;

namespace Sarv.Board;

/// <summary>The part for the student's own hand: what they type, draw and move, together with what the teacher does.</summary>
public sealed partial class BoardStage
{
    /// <summary>The text box that Esc has left already, although it may still be there for a moment.</summary>
    private OpenText? _leaving;

    /// <summary>The student's hand on the board of now. Use it only on the thread of the windows.</summary>
    public BoardTools Tools => _tools;

    public bool Escape()
    {
        OpenText left;
        lock (_gate)
        {
            if (_hand.Text is not { } text || text == _leaving)
            {
                return HideChoice() || HideList();
            }

            _leaving = left = text;
        }

        OnUi(() =>
        {
            // By now it may have been kept, and another be there.
            if (_tools.Text == left)
            {
                _tools.LeaveText();
            }
        });
        return true;
    }

    public void ComeToFront() => OnUi(() =>
    {
        if (IsOpen)
        {
            _window!.ComeToFront();
        }
    });

    // What follows runs on the thread of the windows.

    private BoardTools Equip(Blackboard board, BoardTool tool)
    {
        var tools = new BoardTools(board, View) { Tool = tool };
        tools.Changed += OnHandChanged;
        return tools;
    }

    /// <summary>
    /// The hand hears of a change of the board before <see cref="OnBoardChanged"/> does. What it has let go of then is on the
    /// board already, so the two go together. Else a frame between them would show neither.
    /// </summary>
    private void OnHandChanged()
    {
        if (_isInSteps)
        {
            return;
        }

        lock (_gate)
        {
            (_state, _hand) = (_board.State, _tools.Hand);
        }

        Wake();
    }

    /// <summary>The button for it. An answer that is still coming would go on there.</summary>
    private async Task StartNewAsync()
    {
        await (EndsAnswer?.Invoke() ?? Task.CompletedTask);
        HideChoice();
        HideList();
        StartNew();
    }
}
