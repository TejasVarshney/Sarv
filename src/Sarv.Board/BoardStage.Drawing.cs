using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Sarv.Core.Boards;
using Sarv.Core.Geometry;
using Sarv.Core.Script;

namespace Sarv.Board;

/// <summary>The half that runs on the drawing thread: layout, the pen, movements and frames.</summary>
public sealed partial class BoardStage
{
    /// <summary>How large the content is when the board begins to appear.</summary>
    private const double SettlesFrom = 0.985;

    private static readonly TimeSpan Appearing = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan Leaving = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan Shifting = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan Wiping = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan PictureComing = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan NextLook = TimeSpan.FromMilliseconds(15);
    private static readonly TimeSpan BeforeTryingAgain = TimeSpan.FromSeconds(1);

    private readonly Dictionary<string, (BoardBlock Block, SizeD Most, Made? Made)> _made = [];
    private readonly Dictionary<string, Spot> _spots = [];

    /// <summary>Of pictures that were found while their block could be seen.</summary>
    private readonly Dictionary<string, Glide> _coming = [];
    private BoardState? _placed;

    /// <summary>The block that the student had in hand when the others were placed.</summary>
    private string? _held;

    /// <summary>The block that the view went to last.</summary>
    private string? _followed;
    private BoardFrame? _last;
    private bool _teacherWrites;

    /// <summary>Whether anything of the board is on the graphics card, and since when it is there although the board is closed.</summary>
    private bool _hasGraphics;
    private TimeSpan? _closedSince;

    /// <summary>The opening that the frame being drawn is for. A newer one can come meanwhile, for another place.</summary>
    private object? _drawnFor;
    private Showing _curtainFor;
    private Glide _curtain;
    private double _opacityFrom, _opacityTo, _settlingFrom = 1;

    [SuppressMessage("Design", "CA1031", Justification = "A fault costs the frame, not the whole program.")]
    private void Run()
    {
        while (true)
        {
            TimeSpan? next;
            try
            {
                while (_jobs.TryDequeue(out var job))
                {
                    job();
                }

                lock (_gate)
                {
                    if (_stopping)
                    {
                        break;
                    }

                    next = Now < _notBefore ? _notBefore : null;
                }

                // Drawing waits for the screen, so while something moves there is no other wait.
                if (next is null && Draw(out next))
                {
                    continue;
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                next = Failed(e);
            }

            _alarm.Change(next is { } due ? TimeSpan.FromTicks(Math.Max(0, (due - Now).Ticks)) : Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            if (Now >= next)
            {
                // The clock went on while the alarm was being set, and the alarm counts only from then.
                continue;
            }

            _wake.WaitOne();
        }

        while (_jobs.TryDequeue(out var job))
        {
            job();
        }

        _surface?.Dispose();
    }

    /// <summary>What is being written is taken as written. The board stays, and is drawn as soon as that works again.</summary>
    private TimeSpan? Failed(Exception why)
    {
        Trace.TraceError($"Drawing the blackboard failed: {why}");
        TimeSpan? next = null;
        lock (_gate)
        {
            FinishWriting();
            _repaint = true;

            // A newer opening gets its own try.
            if (_opening is null || _opening == _drawnFor)
            {
                if (_showing == Showing.Open)
                {
                    next = _notBefore = Now + BeforeTryingAgain;
                    EndOpening(why);
                }
                else
                {
                    BeClosed(why);
                }
            }
        }

        HideWhenClosed();
        Tell();
        return next;
    }

    /// <summary>Brings everything to this moment. False when nothing new had to be drawn.</summary>
    /// <param name="next">When to look again.</param>
    private bool Draw(out TimeSpan? next)
    {
        next = null;
        var now = Now;
        BoardState state;
        BoardLook look;
        IBoardSurface surface;
        Showing showing;
        List<Writing> writing;
        string? toShow;
        BoardHand hand;
        bool hasMotion, lost, repaint, isFresh;
        lock (_gate)
        {
            if (_showing == Showing.Closed)
            {
                next = LetGoLater(now);

                // Whether they can be drawn is seen only when it is opened, so they stay in the list until then. The view
                // does not follow them.
                FinishWriting();
                _writing.FindAll(w => w.Id is not null).ForEach(w => w.Started ??= now);
                SayWhoWrites(false);
                return false;
            }

            if (!_canDraw)
            {
                return false;
            }

            (state, look, surface) = (_state, new(_monitor!, _chalk, _state.Page), _surface!);
            (showing, hasMotion, lost, repaint, isFresh) = (_showing, _hasMotion, _lost, _repaint, _isFresh);
            (toShow, _toShow, hand) = (_toShow, null, _hand);
            (_lost, _repaint, _isFresh, _drawnFor) = (false, false, false, _opening);

            // Only those that are in this state, or have been taken from it.
            writing = _writing.FindAll(w => w.Id is not null);
        }

        (_hasGraphics, _closedSince) = (true, null);
        if (lost)
        {
            surface.Reset();
            repaint = true;
        }

        if (isFresh)
        {
            (_curtainFor, _curtain, _opacityFrom, _opacityTo) = (Showing.Closed, default, 0, 0);
        }

        var wiped = Wipe(ref state, writing, showing, hand.Text?.Block, hasMotion && !isFresh, now);
        Place(state, look, surface, writing, hand.Held, hasMotion, isFresh, now);
        if (View.Blocks.FirstOrDefault(b => b.Id == toShow) is { Id: not null, Area: var area })
        {
            View.FollowAgain();
            View.Follow(area, ColumnOf(area, state.Page));
        }

        var written = Write(writing, wiped, showing, hand.Text?.Block, state.Page, now);
        SayWhoWrites(written.Count + wiped.Count > 0);
        var frame = Frame(state, look, showing, wiped, written, hand, hasMotion, now);
        if (written.Count > 0 || frame.IsMoving || _curtain.IsRunning(now) || frame.Blocks.Any(b => !b.IsSettled))
        {
            next = now + NextLook;
        }

        var isNew = repaint || !frame.Shows(_last);
        if (isNew)
        {
            surface.Render(frame);
            _last = frame;
            Painted?.Invoke();
        }

        Shown(showing, now);
        return isNew;
    }

    /// <summary>
    /// What is on the graphics card is most of what a board costs, and the board may stay closed until Sarv quits. Call it
    /// with the lock, while the board is closed.
    /// </summary>
    /// <returns>When it is time for that. Null when there is nothing to let go of.</returns>
    private TimeSpan? LetGoLater(TimeSpan now)
    {
        if (!_hasGraphics)
        {
            return null;
        }

        _closedSince ??= now;
        var due = _closedSince.Value + KeepsGraphics;
        if (now < due)
        {
            return due;
        }

        _jobs.Enqueue(() => _surface?.LetGo());
        Wake();
        (_hasGraphics, _closedSince) = (false, null);
        return null;
    }

    /// <summary>
    /// Wipes off blocks that are to be written anew. Gives how far each of them is.
    /// </summary>
    /// <param name="state">Until such a block is gone, it is in here as it was. So it keeps its room, and nothing below it moves.</param>
    /// <param name="open">In this one the student types now, and nobody sees what was there.</param>
    private Dictionary<string, double> Wipe(ref BoardState state, List<Writing> writing, Showing showing, string? open, bool hasMotion, TimeSpan now)
    {
        var wiped = new Dictionary<string, double>();
        var board = state.Id;
        foreach (var block in writing)
        {
            if (block is not { Id: { } id, Before: { } before } || state.Blocks.FirstOrDefault(b => b.Id == id) is not { } after)
            {
                continue;
            }

            if (block.Started is null)
            {
                var isSeen = _placed?.Id == board && _made.TryGetValue(id, out var known) && known.Made is not null && ReferenceEquals(known.Block.Content, before.Content);
                block.Wiping = isSeen && hasMotion ? Wiping : default;
            }

            bool isFinished;
            lock (_gate)
            {
                isFinished = block.IsFinished || showing == Showing.Closing || id == open || !ReferenceEquals(after.Content, block.Content);
            }

            var wiping = new Glide(block.Started ?? now, block.Wiping);
            if (!isFinished && wiping.IsRunning(now))
            {
                wiped[id] = wiping.Share(now);
                var old = after with { By = before.By, Content = before.Content, Picture = before.Picture };
                state = state with { Blocks = [.. state.Blocks.Select(b => b.Id == id ? old : b)] };
            }
        }

        return wiped;
    }

    /// <summary>Makes the ink of new blocks, and finds the place of all.</summary>
    /// <param name="held">This one stays where it is for now.</param>
    private void Place(BoardState state, BoardLook look, IBoardSurface surface, List<Writing> writing, string? held, bool hasMotion, bool isFresh, TimeSpan now)
    {
        if (_placed?.Id != state.Id)
        {
            _made.Clear();
            _spots.Clear();
            _coming.Clear();
            _followed = null;
        }

        if (ReferenceEquals(_placed, state) && _held == held)
        {
            return;
        }

        var saysOther = false;
        foreach (var block in state.Blocks)
        {
            if (_made.TryGetValue(block.Id, out var known) && BoardLook.IsSameInk(known.Block, block) && known.Most == look.Most)
            {
                _made[block.Id] = known with { Block = block };
                continue;
            }

            var made = surface.Make(block, look);
            _made[block.Id] = (block, look.Most, made);
            var isSameContent = known.Block is { } before && ReferenceEquals(before.Content, block.Content);
            saysOther |= known.Block is not null && !(isSameContent && ReferenceEquals(known.Block.Picture, block.Picture));
            _coming.Remove(block.Id);
            if (hasMotion && !isFresh && isSameContent && known.Made is not null && known.Block!.Picture is null && block.Picture is not null)
            {
                // Reading a picture takes time, and none of its coming should be lost to that.
                _coming[block.Id] = new(Now, PictureComing);
            }

            if (made is null)
            {
                Trace.TraceWarning($"Left out on the blackboard: a {block.Content.GetType().Name} that cannot be drawn");
                if (writing.FindLast(w => w.Id == block.Id) is { } wanted)
                {
                    writing.Remove(wanted);
                    lock (_gate)
                    {
                        _writing.Remove(wanted);
                    }

                    OnUi(() => TakeBack(wanted));
                }
            }
        }

        var drawn = state.Blocks.Where(b => _made[b.Id].Made is not null).ToList();
        var areas = BoardLayout.Place(drawn, b => _made[b.Id].Made!.Size, state.Page);
        foreach (var block in drawn)
        {
            var to = new Pt(areas[block.Id].X, areas[block.Id].Y);
            if (!_spots.TryGetValue(block.Id, out var spot))
            {
                _spots[block.Id] = new(to, to, default);
            }
            else if (block.Id == held)
            {
                _spots[block.Id] = new(spot.To, spot.To, default);
            }
            else if (spot.To != to)
            {
                // One that the student puts somewhere must not lag behind their hand.
                _spots[block.Id] = new(spot.At(now), to, hasMotion && block.PinnedAt is null ? new(now, Shifting) : default);
            }
        }

        foreach (var gone in _made.Keys.Except(state.Blocks.Select(b => b.Id)).ToList())
        {
            _made.Remove(gone);
            _spots.Remove(gone);
            _coming.Remove(gone);
        }

        View.Blocks = [.. drawn.Select(b => (b.Id, areas[b.Id] with { X = _spots[b.Id].To.X, Y = _spots[b.Id].To.Y }))];
        (_placed, _held) = (state, held);
        if (saysOther && _followed is { } last && areas.TryGetValue(last, out var place))
        {
            // It may need less room now, and then what came after it goes back to the page before.
            View.Follow(place, ColumnOf(place, state.Page));
        }
    }

    /// <summary>Moves the pen. Gives how long it has been at each block that is not finished.</summary>
    /// <param name="wiped">To these the hand comes later.</param>
    /// <param name="open">In this one the student types now, so no other hand writes it any more.</param>
    private Dictionary<string, TimeSpan> Write(List<Writing> writing, Dictionary<string, double> wiped, Showing showing, string? open, SizeD page, TimeSpan now)
    {
        var since = new Dictionary<string, TimeSpan>();
        foreach (var block in writing)
        {
            var area = View.Blocks.FirstOrDefault(b => b.Id == block.Id).Area;
            bool isFinished;
            lock (_gate)
            {
                // Without a place, it was taken back meanwhile.
                isFinished = block.IsFinished || showing == Showing.Closing || area == default || block.Id == open;
            }

            // The student took the change back meanwhile, or wrote something else there.
            isFinished = isFinished || (block.Before is not null && !ReferenceEquals(_made[block.Id!].Block.Content, block.Content));

            if (block.Started is null)
            {
                block.Started = now;
                if (area != default)
                {
                    _followed = block.Id;
                    View.Follow(area, ColumnOf(area, page));
                }
            }

            if (wiped.ContainsKey(block.Id!))
            {
                continue;
            }

            if (!isFinished && now - block.Started.Value - block.Wiping is var spent && spent < _made[block.Id!].Made!.Duration)
            {
                since[block.Id!] = spent;
                continue;
            }

            lock (_gate)
            {
                _writing.Remove(block);
            }

            block.Done.TrySetResult();
        }

        return since;
    }

    /// <summary>
    /// From the top to the bottom of the page a block is on. So the view moves on once for each page, and not a little for
    /// each block.
    /// </summary>
    private static RectD ColumnOf(RectD block, SizeD page)
    {
        var column = block with
        {
            Y = (Math.Floor(block.Y / page.Height) * page.Height) + BoardLayout.Margin, Height = page.Height - (2 * BoardLayout.Margin),
        };
        return block.Y >= column.Y && block.Bottom <= column.Bottom ? column : block;
    }

    private BoardFrame Frame(
        BoardState state, BoardLook look, Showing showing, Dictionary<string, double> wiped, Dictionary<string, TimeSpan> since, BoardHand hand, bool hasMotion, TimeSpan now)
    {
        var target = showing == Showing.Closing ? Showing.Closing : Showing.Open;
        if (_curtainFor != target)
        {
            _opacityFrom = _curtain.Between(_opacityFrom, _opacityTo, now);
            _opacityTo = target == Showing.Open ? 1 : 0;
            _settlingFrom = _opacityFrom == 0 ? SettlesFrom : 1;
            _curtain = hasMotion ? new(now, target == Showing.Open ? Appearing : Leaving) : default;
            _curtainFor = target;
        }

        var settling = _curtain.Between(_settlingFrom, 1, now);
        return new(
            look, View.Camera, _curtain.Between(_opacityFrom, _opacityTo, now), settling, View.IsMoving || settling < 1,
            [.. state.Blocks.Where(b => _spots.ContainsKey(b.Id)).Select(Shown)],
            state.Strokes, hand.Text is null ? hand.Chosen : null,
            hand.Trail is { } trail ? new(trail, hand.Points, trail.Home is { } home && _spots.TryGetValue(home, out var spot) ? spot.To : trail.Origin) : null);

        ShownBlock Shown(BoardBlock block)
        {
            var (spot, moved) = (_spots[block.Id], hand.Moving is { } moving && moving.Id == block.Id ? moving.At : (Pt?)null);
            return new(
                block, moved ?? spot.At(now), since.TryGetValue(block.Id, out var spent) ? spent : null, moved is not null || spot.Glide.IsRunning(now),
                _coming.GetValueOrDefault(block.Id).Share(now), block.Id == hand.Text?.Block,
                wiped.TryGetValue(block.Id, out var share) ? share : null);
        }
    }

    private void SayWhoWrites(bool isTeacher)
    {
        if (_teacherWrites != isTeacher)
        {
            _teacherWrites = isTeacher;
            OnUi(() => _window?.TeacherWrites = isTeacher);
        }
    }

    /// <summary>A frame is on the screen.</summary>
    private void Shown(Showing showing, TimeSpan now)
    {
        var isOver = false;
        var hasOpened = false;
        lock (_gate)
        {
            if (showing is Showing.Opening or Showing.Open && _showing == showing && _opening == _drawnFor)
            {
                hasOpened = _showing == Showing.Opening;
                _showing = Showing.Open;
                EndOpening();
            }
            else if (showing == Showing.Closing && _showing == Showing.Closing && !_curtain.IsRunning(now))
            {
                isOver = true;
                BeClosed();
            }
        }

        if (isOver)
        {
            HideWhenClosed();

            // To see from when on it is closed.
            Wake();
        }

        if (hasOpened)
        {
            Tell();
        }
    }

    /// <summary>Where a block is, and where it came from.</summary>
    private readonly record struct Spot(Pt From, Pt To, Glide Glide)
    {
        public Pt At(TimeSpan now) => new(Glide.Between(From.X, To.X, now), Glide.Between(From.Y, To.Y, now));
    }
}
