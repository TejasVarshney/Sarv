using Sarv.Core.Boards;
using Sarv.Core.Geometry;

namespace Sarv.Board;

/// <param name="X">The place on the board that is at the left edge of the window.</param>
/// <param name="Y">The place on the board that is at its top edge.</param>
/// <param name="Zoom">How many units of the window one unit of the board takes.</param>
internal readonly record struct Camera(double X, double Y, double Zoom);

/// <summary>
/// Which part of the board is seen. Places in the window count in units of 1/96 inch, as in WinUI. Any thread may use it.
/// </summary>
public sealed class BoardView(TimeProvider time)
{
    private const double Nearest = 3, Farthest = 0.4;

    /// <summary>The space that is left round the block being written.</summary>
    private const double Spare = 64;

    private static readonly TimeSpan Following = TimeSpan.FromMilliseconds(350);

    private readonly object _gate = new();
    private SizeD _window;
    private SizeD _page;
    private Camera _from = new(0, 0, 1);
    private Camera _to = new(0, 0, 1);
    private Glide _glide;
    private bool _looksElsewhere;
    private bool _isHeld;
    private IReadOnlyList<(string Id, RectD Area)> _blocks = [];

    /// <summary>Another part is to be seen.</summary>
    internal event Action? Changed;

    /// <summary>What is seen now, also in the middle of a movement.</summary>
    internal Camera Camera
    {
        get
        {
            lock (_gate)
            {
                return Seen;
            }
        }
    }

    internal bool IsMoving
    {
        get
        {
            lock (_gate)
            {
                return _glide.IsRunning(Now);
            }
        }
    }

    /// <summary>Without it, the view jumps to the writing.</summary>
    internal bool HasMotion { get; set; } = true;

    /// <summary>Where the blocks are, the topmost last.</summary>
    public IReadOnlyList<(string Id, RectD Area)> Blocks
    {
        get => Volatile.Read(ref _blocks);
        internal set => Volatile.Write(ref _blocks, value);
    }

    /// <summary>
    /// Set while the student types, draws or moves something: what is under their hand must not run away, whatever the
    /// teacher writes. They look at that place then, until the next answer begins.
    /// </summary>
    internal bool IsHeld
    {
        set
        {
            lock (_gate)
            {
                if (_isHeld == value)
                {
                    return;
                }

                _isHeld = value;
                if (value)
                {
                    (_to, _glide, _looksElsewhere) = (Seen, default, true);
                }
            }

            Changed?.Invoke();
        }
    }

    internal SizeD Window
    {
        get
        {
            lock (_gate)
            {
                return _window;
            }
        }
    }

    private TimeSpan Now => time.GetElapsedTime(0);

    private Camera Seen
    {
        get
        {
            var now = Now;
            return new(_glide.Between(_from.X, _to.X, now), _glide.Between(_from.Y, _to.Y, now), _glide.Between(_from.Zoom, _to.Zoom, now));
        }
    }

    public Pt ToBoard(Pt window)
    {
        var camera = Camera;
        return new(camera.X + (window.X / camera.Zoom), camera.Y + (window.Y / camera.Zoom));
    }

    public Pt ToWindow(Pt board)
    {
        var camera = Camera;
        return new((board.X - camera.X) * camera.Zoom, (board.Y - camera.Y) * camera.Zoom);
    }

    /// <summary>
    /// Brings a block into sight, moving as little as possible. When all columns have room in the window, they are in the
    /// middle of it, unless the block is not in sight there, as one that the student put beside them. It does nothing while the student looks elsewhere, which
    /// they do from a <see cref="Pan"/> or <see cref="Zoom"/> until the next answer begins.
    /// </summary>
    public void Follow(RectD block) => Follow(block, block);

    /// <summary>The same, with everything in this area round the block when the window has room for it.</summary>
    internal void Follow(RectD block, RectD around)
    {
        lock (_gate)
        {
            if (_looksElsewhere || _isHeld)
            {
                return;
            }

            if (around.Height + (2 * Spare) <= _window.Height / _to.Zoom)
            {
                block = around;
            }

            // Where the view is going, not where it is: two blocks in a row are one movement.
            var (width, middle) = (_window.Width / _to.Zoom, Middle(_to.Zoom));
            var to = _to with
            {
                X = HasAllColumns(_to.Zoom) && block.X >= middle && block.Right <= middle + width
                    ? middle
                    : Along(_to.X, width, block.X, block.Width),
                Y = Along(_to.Y, _window.Height / _to.Zoom, block.Y, block.Height),
            };
            if (to == _to)
            {
                return;
            }

            Glide(to);
        }

        Changed?.Invoke();
    }

    /// <summary>The student wants to see this block, wherever they look now.</summary>
    internal void GoTo(RectD block)
    {
        lock (_gate)
        {
            _looksElsewhere = true;
            Glide(_to with
            {
                X = Along(_to.X, _window.Width / _to.Zoom, block.X, block.Width),
                Y = Along(_to.Y, _window.Height / _to.Zoom, block.Y, block.Height),
            });
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// Makes everything larger by this factor, or smaller, and keeps the place at this point of the window. Only when it
    /// becomes smaller and all columns have room, they go to the middle, and just the height of the place is kept.
    /// </summary>
    public void Zoom(double by, Pt around) => Look(seen =>
    {
        var zoom = Math.Clamp(seen.Zoom * by, Farthest, Nearest);
        var x = zoom < seen.Zoom && HasAllColumns(zoom) ? Middle(zoom) : seen.X + (around.X / seen.Zoom) - (around.X / zoom);
        return new(x, seen.Y + (around.Y / seen.Zoom) - (around.Y / zoom), zoom);
    });

    /// <summary>Moves the board by this much in the window, as a hand would drag it.</summary>
    public void Pan(double dx, double dy) => Look(seen => seen with { X = seen.X - (dx / seen.Zoom), Y = seen.Y - (dy / seen.Zoom) });

    /// <summary>The topmost block at this place of the board; null when there is none.</summary>
    public string? BlockAt(Pt board) => Blocks.LastOrDefault(b => b.Area.Contains(board)).Id;

    /// <summary>A new answer begins.</summary>
    internal void FollowAgain()
    {
        lock (_gate)
        {
            _looksElsewhere = false;
        }
    }

    /// <summary>Shows the first page of a board that was made in a window of this size.</summary>
    internal void StartAt(SizeD page)
    {
        lock (_gate)
        {
            (_window, _page) = (page, page);

            // Of a column wider than the window, the beginning is shown.
            (_to, _glide, _looksElsewhere) = (new(Math.Min(Middle(1), BoardLayout.Margin), 0, 1), default, false);
        }

        Changed?.Invoke();
    }

    /// <summary>Another window shows the same width of the board, with the same place in the middle.</summary>
    internal void Resize(SizeD window)
    {
        lock (_gate)
        {
            if (window == _window)
            {
                return;
            }

            var seen = Seen;
            var zoom = Math.Clamp(seen.Zoom * window.Width / _window.Width, Farthest, Nearest);
            var x = seen.X + (((_window.Width / seen.Zoom) - (window.Width / zoom)) / 2);
            (_to, _glide) = (new(x, seen.Y, zoom), default);
            _window = window;
        }

        Changed?.Invoke();
    }

    /// <summary>The student decides, and at once: nothing may lag behind their hand.</summary>
    private void Look(Func<Camera, Camera> change)
    {
        lock (_gate)
        {
            (_to, _glide, _looksElsewhere) = (change(Seen), default, true);
        }

        Changed?.Invoke();
    }

    /// <summary>Call it with the lock.</summary>
    private void Glide(Camera to) => (_from, _to, _glide) = (Seen, to, HasMotion ? new(Now, Following) : default);

    private bool HasAllColumns(double zoom) => BoardLayout.ColumnsWidth(_page) <= _window.Width / zoom;

    /// <summary>Where the window has to begin so that the columns are in the middle of it.</summary>
    private double Middle(double zoom) => BoardLayout.Margin + ((BoardLayout.ColumnsWidth(_page) - (_window.Width / zoom)) / 2);

    /// <summary>Where the window has to begin so that the block is in it. Of one that is too large, the beginning is shown.</summary>
    private static double Along(double at, double window, double block, double size)
    {
        if (size >= window)
        {
            return block;
        }

        var spare = Math.Min(Spare, (window - size) / 2);
        return Math.Clamp(at, block + size + spare - window, block - spare);
    }
}
