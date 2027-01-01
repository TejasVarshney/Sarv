using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Sarv.Core.Boards;

namespace Sarv.Board;

/// <summary>The part for the board as files that other programs open.</summary>
public sealed partial class BoardStage
{
    /// <summary>A board of many pages takes some seconds. A disk that does not answer must not hold the rest up for ever.</summary>
    private static readonly TimeSpan ExportsLimit = TimeSpan.FromSeconds(12);

    /// <summary>The choice of how to export is over the board. Changed with the lock.</summary>
    private bool _asksHow;

    /// <summary>The last export. Each waits for the one before. Changed with the lock.</summary>
    private Task _exporting = Task.CompletedTask;

    /// <summary>An export is over, well or not. Comes on any thread.</summary>
    public event Action<Exported>? Exported;

    /// <summary>Without it there is no button for it.</summary>
    public BoardExports? Exports { get; init; }

    private static bool IsEmpty(BoardState board) => board is { Blocks.Count: 0, Strokes.Count: 0 };

    /// <summary>
    /// Writes the board as it is now, in its colours of now, while it can be used and changed. Call it on the thread of the
    /// windows.
    /// </summary>
    public void Export(ExportKind kind)
    {
        HideChoice();
        _tools.Finish();
        var (board, chalk) = (_board.State, ChalkOf(_settings.Current));
        if (Exports is not { } exports || IsEmpty(board))
        {
            return;
        }

        lock (_gate)
        {
            _exporting = ExportAfter(_exporting);
        }

        async Task ExportAfter(Task before)
        {
            // However that one ended, this one is wanted too.
            await before.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            TellExported(await Task.Run(() => exports.Write(board, chalk, kind)).ConfigureAwait(false));
        }
    }

    [SuppressMessage("Design", "CA1031", Justification = "A fault in a listener must not stop the next export.")]
    private void TellExported(Exported exported)
    {
        try
        {
            Exported?.Invoke(exported);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceError($"A listener to the exports failed: {e}");
        }
    }

    /// <summary>Nothing more is written by an export after this. It never fails.</summary>
    private async Task ExportsEnd()
    {
        Task last;
        lock (_gate)
        {
            last = _exporting;
        }

        // One that failed is over as well.
        await last.WaitAsync(ExportsLimit, _time).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (!last.IsCompleted)
        {
            Trace.TraceWarning("An export did not end in time.");
        }
    }

    /// <summary>The button: the choice comes, or goes again. Call it on the thread of the windows.</summary>
    private void AskHow()
    {
        if (HideChoice())
        {
            return;
        }

        HideList();
        _tools.Finish();
        lock (_gate)
        {
            if (_showing is not (Showing.Opening or Showing.Open))
            {
                return;
            }

            _asksHow = true;
        }

        Window().AsksHowToExport = true;
    }

    /// <returns>False when it was not there.</returns>
    private bool HideChoice()
    {
        lock (_gate)
        {
            if (!_asksHow)
            {
                return false;
            }

            _asksHow = false;
        }

        OnUi(ClearChoice);
        return true;
    }

    private void ClearChoice()
    {
        bool asks;
        lock (_gate)
        {
            asks = _asksHow;
        }

        if (!asks)
        {
            _window?.AsksHowToExport = false;
        }
    }
}
