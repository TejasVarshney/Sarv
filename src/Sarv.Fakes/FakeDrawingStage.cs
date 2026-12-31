using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Seeing;

namespace Sarv.Fakes;

public sealed class FakeDrawingStage(TimeProvider time, CallLog? log = null) : IDrawingStage
{
    private readonly object _gate = new();
    private readonly List<(Guid Id, ScreenPicture Picture)> _answers = [];
    private List<DrawnItem> _items = [];
    private bool _hidden;

    public event Action? Changed;

    /// <summary>How long every drawing takes.</summary>
    public TimeSpan Length { get; set; } = TimeSpan.FromSeconds(0.5);

    /// <summary>False makes it look as if the page moved while the AI was thinking.</summary>
    public bool Unmoved { get; set; } = true;

    /// <summary>Set to make the next drawing fail.</summary>
    public bool FailOnce { get; set; }

    public bool HasDrawings => Items.Count > 0;

    public bool Hidden
    {
        get => _hidden;
        set
        {
            _hidden = value;
            log?.Add(value ? "hide" : "show");
            Changed?.Invoke();
        }
    }

    public IReadOnlyList<DrawnItem> Items
    {
        get
        {
            lock (_gate)
            {
                return [.. _items];
            }
        }
    }

    public void Begin(Guid answer, ScreenPicture picture)
    {
        log?.Add("begin");
        lock (_gate)
        {
            _answers.Add((answer, picture));
            OpenAnswers++;
        }
    }

    public async Task DrawAsync(Guid answer, ScriptCommand command, CancellationToken ct)
    {
        if (FailOnce)
        {
            FailOnce = false;
            throw new InvalidOperationException("The graphics card was reset.");
        }

        lock (_gate)
        {
            var known = _answers.Find(a => a.Id == answer);
            if (known.Picture is null)
            {
                return;
            }

            _items.Add(new(answer, command, command, DrawnState.Visible, known.Picture));
        }

        log?.Add($"draw {ScriptWriter.Line(command)}");
        Changed?.Invoke();
        try
        {
            await Task.Delay(Length, time, ct);
        }
        catch (OperationCanceledException)
        {
            // Completed at once.
        }
    }

    /// <summary>Changes what became of the drawings, as when a window closes.</summary>
    public void Become(Func<DrawnItem, DrawnItem> change)
    {
        lock (_gate)
        {
            _items = [.. _items.Select(change)];
        }

        Changed?.Invoke();
    }

    public bool IsUnmoved(Guid answer, RectD area) => Unmoved;

    /// <summary>Answers begun and not ended.</summary>
    public int OpenAnswers { get; private set; }

    public void End(Guid answer)
    {
        log?.Add("end");
        lock (_gate)
        {
            OpenAnswers--;
        }
    }

    public void UndoLast()
    {
        log?.Add("undo");
        Guid? last;
        lock (_gate)
        {
            last = _items.Count > 0 ? _items[^1].Answer : null;
        }

        if (last is { } answer)
        {
            Take(answer);
        }
    }

    public void Remove(Guid answer)
    {
        log?.Add("remove");
        Take(answer);
    }

    private void Take(Guid answer)
    {
        lock (_gate)
        {
            _answers.RemoveAll(a => a.Id == answer);
            _items.RemoveAll(i => i.Answer == answer);
        }

        Changed?.Invoke();
    }

    public void Clear()
    {
        log?.Add("clear");
        lock (_gate)
        {
            _answers.Clear();
            _items.Clear();
        }

        Changed?.Invoke();
    }

    public void Dispose()
    {
    }
}
