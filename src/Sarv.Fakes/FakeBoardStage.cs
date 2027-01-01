using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Core.Seeing;

namespace Sarv.Fakes;

/// <summary>A board without a window. Blocks are on it at once, and take their time to be written.</summary>
public sealed class FakeBoardStage(TimeProvider time, CallLog? log = null) : IBoardStage
{
    private readonly object _gate = new();
    private Blackboard _board = Empty(time);
    private MonitorInfo? _monitor;
    private TaskCompletionSource? _closing;

    public event Action? Changed;

    /// <summary>How long every block takes.</summary>
    public TimeSpan Length { get; set; } = TimeSpan.FromSeconds(0.5);

    /// <summary>How long it takes to open.</summary>
    public TimeSpan OpenDelay { get; set; }

    /// <summary>Set to make opening fail.</summary>
    public Exception? FailToOpen { get; set; }

    /// <summary>Set to make the next block fail.</summary>
    public bool FailOnce { get; set; }

    public bool OwnsEscape { get; set; } = true;

    public bool IsComposing { get; set; }

    public Func<Task>? EndsAnswer { get; set; }

    /// <summary>Whether the list of boards is over the board.</summary>
    public bool HasList { get; set; }

    /// <summary>Whether the student is typing on it.</summary>
    public bool HasTextBox { get; set; }

    public bool IsOpen => Monitor is not null;

    public MonitorInfo? Monitor
    {
        get
        {
            lock (_gate)
            {
                return _monitor;
            }
        }
    }

    public BoardSight Sight
    {
        get
        {
            var state = State;
            return new(state.Id, state.Title, [.. state.Blocks.Select(b => (b.Id, b.By, b.Content))], state.Talk);
        }
    }

    public BoardState State
    {
        get
        {
            lock (_gate)
            {
                return _board.State;
            }
        }
    }

    /// <summary>What it was opened with last.</summary>
    public ScreenPicture? From { get; private set; }

    public bool CanKeepScreen => From is not null;

    /// <summary>Whether another window lies over the board.</summary>
    public bool IsUnderOthers { get; set; }

    public ScreenPicture? OpenedFrom =>
        IsOpen && !IsUnderOthers && State is { Blocks.Count: 0, Strokes.Count: 0 } board && board.Talk.All(t => t.IsStudent) ? From : null;

    public async Task OpenAsync(MonitorInfo monitor, ScreenPicture? from, CancellationToken ct)
    {
        log?.Add("board open");
        From = from;
        if (OpenDelay > TimeSpan.Zero)
        {
            // Closed in between, it ends without a fault, as the real one does.
            var closing = _closing = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var opening = Task.Delay(OpenDelay, time, ct);
            if (await Task.WhenAny(opening, closing.Task) == closing.Task)
            {
                return;
            }

            await opening;
        }

        if (FailToOpen is { } failure)
        {
            throw failure;
        }

        lock (_gate)
        {
            _monitor = monitor;
        }

        log?.Add("board is open");
        Changed?.Invoke();
    }

    public void KeepScreen() => From = null;

    public async Task WriteAsync(Guid answer, ScriptCommand command, CancellationToken ct)
    {
        if (FailOnce)
        {
            FailOnce = false;
            throw new InvalidOperationException("The graphics card was reset.");
        }

        var line = ScriptWriter.Line(command);
        lock (_gate)
        {
            if (command is Change change)
            {
                _board.Replace(change.Block, change.To, Writer.Teacher);
            }
            else
            {
                _board.Add(answer, Writer.Teacher, command);
            }
        }

        log?.Add($"write {line}");
        Changed?.Invoke();
        try
        {
            await Task.Delay(Length, time, ct);
            log?.Add($"written {line}");
        }
        catch (OperationCanceledException)
        {
            // Whole at once.
            log?.Add($"finished {line}");
        }
    }

    public void AddTalk(TalkLine line)
    {
        lock (_gate)
        {
            _board.AddTalk(line);
        }

        Changed?.Invoke();
    }

    public void Undo()
    {
        log?.Add("board undo");
        lock (_gate)
        {
            _board.Undo();
        }

        Changed?.Invoke();
    }

    public void StartNew()
    {
        log?.Add("board new");
        From = null;
        lock (_gate)
        {
            _board = Empty(time);
        }

        Changed?.Invoke();
    }

    public bool Escape()
    {
        var hadOne = HasTextBox || HasList;
        (HasTextBox, HasList) = (false, HasTextBox && HasList);
        return hadOne;
    }

    public void ComeToFront() => log?.Add("board to front");

    public void Close()
    {
        log?.Add("board close");
        From = null;
        lock (_gate)
        {
            _monitor = null;
        }

        _closing?.TrySetResult();
        Changed?.Invoke();
    }

    public void Dispose()
    {
    }

    private static Blackboard Empty(TimeProvider time) => new(new(Guid.NewGuid(), "", time.GetUtcNow(), new(1536, 960), [], [], []));
}
