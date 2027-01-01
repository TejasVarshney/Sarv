using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.Board;

/// <summary>The part for older boards: their list, choosing one, and coming back to it.</summary>
public sealed partial class BoardStage
{
    private const int ListedAtFirst = 50;

    // Only the thread of the windows changes these.
    private object? _choice;
    private int _most = ListedAtFirst;

    /// <summary>The newest wish for the list of boards. Null when it is not wanted.</summary>
    private object? _list;

    /// <summary>
    /// Opens the board with the list of boards on it. Nobody asks about the screen, so no picture of it is taken, and
    /// nothing is sent.
    /// </summary>
    public async Task OpenListAsync(MonitorInfo monitor, CancellationToken ct)
    {
        ShowList(ListedAtFirst);
        if (!IsOpen)
        {
            await OpenAsync(monitor, null, ct);
        }
    }

    public bool HideList()
    {
        lock (_gate)
        {
            if (_list is null)
            {
                return false;
            }

            _list = null;
        }

        OnUi(ClearList);
        return true;
    }

    // What follows runs on the thread of the windows.

    private void ClearList()
    {
        lock (_gate)
        {
            if (_list is not null)
            {
                return;
            }
        }

        if (_window is not null)
        {
            _window.List = null;
        }
    }

    /// <param name="problem">See <see cref="BoardList"/>.</param>
    private void ShowList(int most, string? problem = null)
    {
        if (Keeper is not { } keeper)
        {
            return;
        }

        var wish = new object();
        lock (_gate)
        {
            _list = wish;
        }

        Later(async () =>
        {
            _most = most;
            var boards = await Task.Run(async () =>
            {
                // The board of now belongs in it, as it is now.
                await keeper.FlushAsync();
                return keeper.List(most + 1);
            });
            lock (_gate)
            {
                if (_list != wish)
                {
                    return;
                }
            }

            Window().List = new([.. boards.Take(most)], boards.Count > most, keeper.PathOf(_board.State.Id), problem);
        });
    }

    /// <summary>What a click on a board in the list does. Call it on the thread of the windows, while the list is there.</summary>
    [SuppressMessage("Design", "CA1031", Justification = "The student is told, and the board of now stays.")]
    public async Task ChooseAsync(KeptBoard chosen)
    {
        var choice = _choice = new();
        if (chosen.Path == Keeper!.PathOf(_board.State.Id))
        {
            HideList();
            return;
        }

        BoardState board;
        try
        {
            var page = WindowSize();
            board = await Task.Run(() => Keeper.Open(chosen.Path, page));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceWarning($"A board could not be opened: {e}");
            if (IsWanted())
            {
                ShowList(_most, Words.CannotOpen);
            }

            return;
        }

        if (!IsWanted())
        {
            return;
        }

        // Or its next sentence would be written on the board that comes now.
        await (EndsAnswer?.Invoke() ?? Task.CompletedTask);
        if (IsWanted())
        {
            Reopen(board);
            HideList();
        }

        // By now the student may have closed the list, or chosen another.
        bool IsWanted()
        {
            lock (_gate)
            {
                return _list is not null && _choice == choice;
            }
        }
    }

    /// <summary>Shows a board as it was left. The picture of the screen stays: perhaps it is for this board.</summary>
    private void Reopen(BoardState board)
    {
        lock (_gate)
        {
            FinishWriting();
        }

        Show(new(board));
        KeepNow();
        if (WindowSize() is { } window)
        {
            View.Resize(window);
        }

        foreach (var block in board.Blocks)
        {
            // It was left while the picture was looked for.
            if (block is { Content: Picture wanted, Picture: null })
            {
                if (FindsPictures)
                {
                    _ = FindAsync(block.Id, wanted, _searching.Token);
                }
                else
                {
                    _board.GiveUpPicture(block.Id, wanted);
                }
            }
        }
    }
}
