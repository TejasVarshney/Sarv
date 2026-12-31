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
        }
    }

    public async Task DrawAsync(Guid answer, ScriptCommand command, CancellationToken ct)
    {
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

    public void UndoLast()
    {
        log?.Add("undo");
        lock (_gate)
        {
            if (_answers.Count > 0)
            {
                var last = _answers[^1].Id;
                _answers.RemoveAt(_answers.Count - 1);
                _items.RemoveAll(i => i.Answer == last);
            }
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
