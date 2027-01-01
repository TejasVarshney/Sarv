using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Ink;

namespace Sarv.Board.Tests;

/// <summary>Takes the place of the window and its surface, and remembers what it was told to show.</summary>
internal sealed class StandInWindow : IBoardWindow, IBoardSurface
{
    /// <summary>A text that no pen can write.</summary>
    public const string Impossible = "impossible";

    private readonly object _gate = new();
    private readonly List<BoardFrame> _frames = [];

    public event Action? MonitorChanged;

    public event Action? CloseAsked;

    public event Action? ListAsked;

    public event Action? MoreAsked;

    public event Action<KeptBoard>? Chosen;

    public event Action? KeepScreenAsked;

    public event Action? NewAsked;

    public event Action? ExportAsked;

    public event Action<ExportKind>? ExportChosen;

    public event Action? Lost;

    public bool CanKeepScreen { get; set; }

    public bool CanExport { get; set; }

    public bool AsksHowToExport { get; set; }

    public BoardList? List { get; set; }

    public MonitorInfo Monitor { get; private set; } = new("none", default, 1, true);

    public IBoardSurface Surface => this;

    public bool HasMotion { get; set; } = true;

    public Chalk Chalk { get; set; } = Chalk.Dark;

    public bool? AsksForFront { get; private set; }

    bool IBoardWindow.AsksForFront
    {
        set => AsksForFront = value;
    }

    public nint Handle => 42;

    public bool OwnsEscape { get; set; } = true;

    public bool IsUnderOthers { get; set; }

    public bool IsComposing { get; set; }

    public int TimesInFront { get; private set; }

    public void ComeToFront() => TimesInFront++;

    public BoardTools Tools { get; set; } = null!;

    public bool TeacherWrites { get; set; }

    /// <summary>How often ink was made.</summary>
    public int Inks { get; private set; }

    public bool IsShown { get; private set; }

    public bool IsDisposed { get; private set; }

    public int Resets { get; private set; }

    /// <summary>Set to make drawing fail until it is null again.</summary>
    public Exception? Fail { get; set; }

    /// <summary>Set to keep the window from being ready.</summary>
    public Task Ready { get; set; } = Task.CompletedTask;

    /// <summary>Set to make showing it fail until it is null again.</summary>
    public Exception? FailToShow { get; set; }

    /// <summary>Comes on the drawing thread, before a block that cannot be drawn is refused.</summary>
    public Action? Refusing { get; set; }

    /// <summary>Comes on the drawing thread, before a frame is on the screen.</summary>
    public Action? Rendering { get; set; }

    /// <summary>Of the whole window, as the last frame or hiding left it.</summary>
    public double Opacity { get; private set; }

    /// <summary>Of blocks whose height is not 100.</summary>
    public Dictionary<string, double> Heights { get; } = [];

    public List<string> Asked { get; } = [];

    public IReadOnlyList<BoardFrame> Frames
    {
        get
        {
            lock (_gate)
            {
                return [.. _frames];
            }
        }
    }

    /// <summary>What is on the screen now.</summary>
    public BoardFrame? Shown => Frames is [.., var last] ? last : null;

    public Task GetReadyAsync(MonitorInfo monitor)
    {
        Asked.Add("ready");
        return Ready;
    }

    public async Task ShowAsync(MonitorInfo monitor)
    {
        (Monitor, IsShown) = (monitor, true);
        if (FailToShow is { } failure)
        {
            throw failure;
        }

        await Ready;
    }

    public void Hide() => (IsShown, Opacity) = (false, 0);

    public Made? Make(BoardBlock block, BoardLook look)
    {
        if (Fail is { } failure)
        {
            throw failure;
        }

        if (block.Content is BoardText { Text: Impossible })
        {
            Refusing?.Invoke();
            return null;
        }

        Inks++;
        return new(new(500, block.Picture is not null ? 40 : Heights.GetValueOrDefault(block.Id, 100)), TimeSpan.FromSeconds(1));
    }

    public void Render(BoardFrame frame)
    {
        if (Fail is { } failure)
        {
            throw failure;
        }

        Rendering?.Invoke();
        Opacity = frame.Opacity;
        lock (_gate)
        {
            _frames.Add(frame);
        }

        // A real one waits for the screen's next refresh.
        Thread.Sleep(1);
    }

    public void Reset() => Resets++;

    /// <summary>How often everything on the graphics card was let go of.</summary>
    public int LetGoes { get; private set; }

    public void LetGo() => LetGoes++;

    public void AskToClose() => CloseAsked?.Invoke();

    public void AskForList() => ListAsked?.Invoke();

    public void AskForMore() => MoreAsked?.Invoke();

    public void Choose(KeptBoard board) => Chosen?.Invoke(board);

    public void AskToExport() => ExportAsked?.Invoke();

    public void ChooseExport(ExportKind kind) => ExportChosen?.Invoke(kind);

    public void AskForNew() => NewAsked?.Invoke();

    public void AskToKeepScreen() => KeepScreenAsked?.Invoke();

    public void Lose() => Lost?.Invoke();

    public void MoveTo(MonitorInfo monitor)
    {
        Monitor = monitor;
        MonitorChanged?.Invoke();
    }

    public void Dispose() => IsDisposed = true;
}
