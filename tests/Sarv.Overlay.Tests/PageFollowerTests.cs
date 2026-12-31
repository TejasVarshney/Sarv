// The token given to DrawAsync completes a drawing. It does not stop a test.
#pragma warning disable xUnit1051
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Core.Seeing;
using Sarv.Core.Tracking;
using Sarv.Fakes;
using Sarv.Windows;
using static Sarv.Core.Tests.Tracking.TestPages;

namespace Sarv.Overlay.Tests;

/// <summary>Drawings and pages together: two windows with made-up pages, side by side.</summary>
public abstract class TwoPages : IDisposable
{
    private protected const long First = 1, Second = 2;
    private protected static readonly MonitorInfo Monitor = new(@"\\.\DISPLAY1", new(0, 0, 1400, 1000), 1, true);
    private protected static readonly MonitorInfo Large = new(@"\\.\DISPLAY2", new(1400, 0, 1400, 1500), 1.5, false);
    private protected static readonly RectD FirstThen = new(50, 50, 600, 900);
    private protected static readonly RectD SecondThen = new(700, 50, 600, 900);
    private protected static readonly GrayFrame PageOne = Page(1), PageTwo = Page(2), OtherPage = Page(99);
    private protected static readonly Circle OnFirst = new(new(250, 500), 60, 40, null, null);
    private protected static readonly Circle OnSecond = new(new(900, 500), 60, 40, null, null);

    private protected readonly ManualTime _time = new();
    private protected readonly FakeWindowTracker _windows = new();
    private protected readonly StandInScreen _screen;
    private protected readonly List<StandInCanvas> _canvases = [];
    private protected readonly DrawingStage _stage;
    private protected RectD _first = FirstThen;

    protected TwoPages()
    {
        _screen = new(_time);
        Place();
        Show(0, 0);
        _stage = new(_windows, _screen.Open, new FakeSettings(new() { DrawingsFollow = true }), _time, () => [Monitor, Large], m =>
        {
            lock (_canvases)
            {
                _canvases.Add(new(m));
                return _canvases[^1];
            }
        });
    }

    public void Dispose() => _stage.Dispose();

    private protected static readonly Guid Drawing = Guid.NewGuid();

    private protected Followed Followed(Circle circle) =>
        new(Drawing, Guid.Empty, Picture(), new(First, FirstThen, Monitor), circle.Area()!.Value, true);

    private protected IReadOnlyList<InkedItem> Frames
    {
        get
        {
            lock (_canvases)
            {
                return [.. _canvases.SelectMany(c => c.Frames).SelectMany(f => f)];
            }
        }
    }

    private protected Pt Centre(int item) => _stage.Items[item].Command switch
    {
        Circle c => c.Center,
        Box b => new(b.Rect.X + (b.Rect.Width / 2), b.Rect.Y + (b.Rect.Height / 2)),
        _ => default,
    };

    private protected void Place() => _windows.Set(new(First, _first, false), new(Second, SecondThen, false));

    /// <summary>Shows both pages, scrolled down by so much.</summary>
    private protected void Show(int first, int second, IEnumerable<RectD>? ink = null) =>
        _screen.Show(Monitor, [(_first, View(PageOne, 0, first)), (SecondThen, View(PageTwo, 0, second))], ink);

    private protected void Paint(params (RectD, GrayFrame)[] windows)
    {
        _screen.Show(Monitor, windows);
        _screen.Show(Large, windows);
    }

    /// <summary>Our ink where it is shown now.</summary>
    private protected List<RectD> Ink()
    {
        StandInCanvas canvas;
        lock (_canvases)
        {
            canvas = _canvases[0];
        }

        return [.. canvas.Shown.SelectMany(i =>
        {
            using var ink = StageItem.Prepare(i.Item, i.Style);
            return ink.Pieces(new(i.LabelAt.X, i.LabelAt.Y)).Select(p => p with { X = p.X + i.Shift.X, Y = p.Y + i.Shift.Y }).ToList();
        })];
    }

    /// <summary>As a program draws the same page on a monitor with a larger scale.</summary>
    private protected static GrayFrame Enlarged(GrayFrame page, double by)
    {
        var (width, height) = ((int)(page.Width * by), (int)(page.Height * by));
        var pixels = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (fromX, fromY) = (Math.Min(((x + 0.5) / by) - 0.5, page.Width - 1.001), Math.Min(((y + 0.5) / by) - 0.5, page.Height - 1.001));
                var (left, top) = ((int)Math.Max(0, fromX), (int)Math.Max(0, fromY));
                var (partX, partY) = (Math.Max(0, fromX - left), Math.Max(0, fromY - top));
                double At(int dx, int dy) => page.Pixels[((top + dy) * page.Width) + left + dx];
                pixels[(y * width) + x] = (byte)((((At(0, 0) * (1 - partX)) + (At(1, 0) * partX)) * (1 - partY)) + (((At(0, 1) * (1 - partX)) + (At(1, 1) * partX)) * partY));
            }
        }

        return new(pixels, width, height);
    }

    private protected ScreenPicture Picture() => FakeScreenReader.PictureOf(Monitor) with { Grey = _screen.Grey(Monitor), Windows = _windows.All() };

    private protected Guid Begin()
    {
        var answer = Guid.NewGuid();
        _stage.Begin(answer, Picture());
        return answer;
    }

    /// <summary>Draws it to the end, once its place was found.</summary>
    private protected async Task Draw(Guid answer, ScriptCommand command)
    {
        var count = _stage.Items.Count;
        var drawing = _stage.DrawAsync(answer, command, default);

        // Each time long enough to know that the latest picture still holds. The first may come before the follower has
        // heard of the drawing. Together they are too short for it to begin without knowing its place.
        for (var i = 0; i < 2 && _stage.Items.Count == count; i++)
        {
            Advanced(0.04);
            SpinWait.SpinUntil(() => _stage.Items.Count > count, i == 0 ? 60 : 1000);
        }

        Eventually(() => Advanced(0.2) && drawing.IsCompleted);
        await drawing;
    }

    /// <summary>Time enough for everything that is still to be done.</summary>
    private protected void Settle()
    {
        for (var i = 0; i < 30; i++)
        {
            Advanced(0.02);
            Thread.Sleep(5);
        }
    }

    private protected bool Advanced(double seconds = 0.01)
    {
        _time.Advance(TimeSpan.FromSeconds(seconds));
        return true;
    }

    private protected static void Near(Pt expected, Pt actual, double most) =>
        Assert.True(Math.Abs(expected.X - actual.X) <= most && Math.Abs(expected.Y - actual.Y) <= most, $"{actual} instead of {expected}");

    private protected static void Eventually(Func<bool> done)
    {
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(5); Thread.Sleep(2))
        {
            if (done())
            {
                return;
            }
        }

        Assert.Fail("It did not happen within 5 s.");
    }
}

public sealed class PageFollowerTests : TwoPages
{
    [Theory]
    [InlineData(200)]
    [InlineData(-120)]
    public void Scrolled_while_thinking_lands_on_the_right_spot(int by)
    {
        Show(300, 0);
        var answer = Begin();
        Show(300 + by, 0);
        _ = _stage.DrawAsync(answer, OnFirst, default);

        // The clock stands still, so the drawing cannot have begun for want of a picture.
        Eventually(() => Frames.Count > 0);
        Assert.Equal(new Pt(250, 500 - by), Centre(0));
        Assert.All(Frames, f => Assert.Equal(new Pt(0, -by), f.Shift));
    }

    [Fact]
    public async Task Scrolled_out_of_sight_while_thinking_is_not_shown_until_it_returns()
    {
        var answer = Begin();
        Show(700, 0);
        await Draw(answer, OnFirst);
        Assert.Equal(DrawnState.ScrolledAway, _stage.Items[0].State);
        Assert.Empty(Frames);
        Show(100, 0);
        Eventually(() => Advanced() && _stage.Items[0].State == DrawnState.Visible && Centre(0) == new Pt(250, 400));
        Eventually(() => Advanced() && Frames.Count > 0);
        Assert.All(Frames, f => Assert.Equal(new Pt(0, -100), f.Shift));
    }

    [Fact]
    public async Task Changed_beyond_recognition_while_thinking_is_faint_from_the_first_stroke()
    {
        var answer = Begin();
        Paint((_first, View(OtherPage, 0, 0)), (SecondThen, View(PageTwo, 0, 0)));
        await Draw(answer, OnFirst);
        Assert.Equal(DrawnState.Faint, _stage.Items[0].State);
        Assert.All(Frames, f => Assert.Equal(0.25f, f.Opacity));
        Assert.NotEmpty(Frames);
    }

    [Fact]
    public async Task Only_the_scrolled_windows_drawing_moves()
    {
        var answer = Begin();
        await Draw(answer, OnFirst);
        await Draw(answer, OnSecond);
        foreach (var y in new[] { 150, 400, 250 })
        {
            Show(0, y);
            Eventually(() => Advanced() && Centre(1) == new Pt(900, 500 - y));
            Assert.Equal(new Pt(250, 500), Centre(0));
        }

        Assert.All(Frames.Where(f => f.Item.Command == OnFirst), f => Assert.Equal((default(Pt), 1f), (f.Shift, f.Opacity)));
    }

    [Fact]
    public async Task Nothing_is_read_while_hidden_or_empty()
    {
        Settle();
        Assert.Equal(0, _screen.Opened);

        // From Begin on, because the page may move before the first drawing, but not after an answer without any.
        var spoken = Begin();
        Eventually(() => _screen.OpenNow == 1);
        _stage.End(spoken);
        Eventually(() => _screen.OpenNow == 0);

        var answer = Begin();
        await Draw(answer, OnFirst);
        _stage.End(answer);
        Settle();
        Assert.Equal(1, _screen.OpenNow);
        _stage.Hidden = true;
        Eventually(() => _screen.OpenNow == 0);
        _stage.Hidden = false;
        Eventually(() => _screen.OpenNow == 1);
        _windows.Set(new(First, FirstThen, true), new(Second, SecondThen, false));
        Eventually(() => _screen.OpenNow == 0);
        Place();
        Eventually(() => _screen.OpenNow == 1);
        _stage.Clear();
        Eventually(() => _screen.OpenNow == 0);
        var reads = _screen.Reads;
        Settle();
        Assert.Equal(reads, _screen.Reads);
    }

    /// <summary>Spec 4.2: while drawings are hidden, nothing is compared.</summary>
    [Fact]
    public async Task Nothing_is_read_while_hidden_during_an_answer()
    {
        await Draw(Begin(), OnFirst);
        Assert.Equal(1, _screen.OpenNow);
        _stage.Hidden = true;
        Eventually(() => _screen.OpenNow == 0);
        _stage.Hidden = false;
        Eventually(() => _screen.OpenNow == 1);
    }

    [Theory]
    [InlineData("closed")]
    [InlineData("minimised")]
    [InlineData("hidden")]
    [InlineData("unreadable")]
    public async Task What_cannot_be_looked_for_costs_nothing(string why)
    {
        var answer = Begin();
        await Draw(answer, OnFirst);
        switch (why)
        {
            case "closed":
                _windows.Set(new WindowPlace(First, _first, false));
                break;
            case "minimised":
                _windows.Set(new(First, _first, false), new(Second, SecondThen, true));
                break;
            case "hidden":
                _stage.Hidden = true;
                break;
            default:
                _screen.CannotOpenOn = Large.DeviceName;
                _windows.Set(new(First, _first, false), new(Second, new(1450, 60, 900, 1350), false));
                break;
        }

        await Draw(answer, OnSecond);
        Settle();
        var (reads, clock) = (_screen.Reads, Stopwatch.StartNew());
        Thread.Sleep(500);
        Assert.InRange((_screen.Reads - reads) / clock.Elapsed.TotalSeconds, 0, 250);
    }

    /// <summary>A slide with a word on it, or a plain wallpaper.</summary>
    [Fact]
    public async Task On_a_page_with_almost_nothing_on_it_a_drawing_is_clear_while_nothing_changes()
    {
        Paint((_first, Blank(240)), (SecondThen, View(PageTwo, 0, 0)));
        await Draw(Begin(), OnFirst);
        Settle();
        Assert.Equal(DrawnState.Visible, _stage.Items[0].State);
        Assert.All(Frames, f => Assert.Equal(1f, f.Opacity));
        Show(0, 0);
        Eventually(() => Advanced() && _stage.Items[0].State == DrawnState.Faint);
    }

    [Fact]
    public void A_lost_drawing_is_searched_five_times_a_second()
    {
        using var follower = new PageFollower(_screen.Open, _windows, _time, new InkMask());
        follower.Want([Monitor], [], [Followed(OnFirst)]);
        follower.Step(TimeSpan.Zero);
        Assert.Equal((true, new Follow(default, FollowState.Following)), follower.Find(Drawing));
        var before = follower.Searches;
        for (var i = 0; i < 100; i++)
        {
            // Something else on every picture for a second, like a film.
            _time.Advance(TimeSpan.FromMilliseconds(10));
            Paint((_first, View(OtherPage, 0, i * 7)));
            follower.Step(TimeSpan.Zero);
        }

        Assert.Equal(FollowState.Lost, follower.Find(Drawing).Follow!.Value.State);
        Assert.InRange(follower.Searches - before, 4, 6);
    }

    /// <summary>The screen stands still again, so no further picture will come to search in.</summary>
    [Fact]
    public void The_last_picture_is_searched_even_when_it_came_too_soon()
    {
        using var follower = new PageFollower(_screen.Open, _windows, _time, new InkMask());
        follower.Want([Monitor], [], [Followed(OnFirst)]);
        follower.Step(TimeSpan.Zero);
        Paint((_first, View(OtherPage, 0, 0)));
        follower.Step(TimeSpan.Zero);
        Assert.Equal(FollowState.Lost, follower.Find(Drawing).Follow!.Value.State);
        _time.Advance(TimeSpan.FromMilliseconds(20));
        Show(60, 0);
        follower.Step(TimeSpan.Zero);
        Assert.Equal(FollowState.Lost, follower.Find(Drawing).Follow!.Value.State);
        _time.Advance(TimeSpan.FromMilliseconds(200));
        follower.Step(TimeSpan.Zero);
        Assert.Equal(new Follow(new(0, -60), FollowState.Following), follower.Find(Drawing).Follow);
    }

    [Fact]
    public async Task It_reopens_after_the_source_was_cut_off()
    {
        await Draw(Begin(), OnFirst);
        _screen.CutOff();
        Show(130, 0);
        Eventually(() => Advanced() && Centre(0) == new Pt(250, 370));
        Assert.True(_screen.Opened > 1);
    }

    /// <summary>The page went further than one screen, so the picture of the question has nothing in common with it.</summary>
    [Fact]
    public async Task A_new_drawing_on_a_page_scrolled_far_since_is_known_to_be_out_of_sight()
    {
        var answer = Begin();
        await Draw(answer, OnFirst);
        foreach (var y in new[] { 300, 600, 900, 1200 })
        {
            Show(y, 0);
            var there = 500 - y;
            Eventually(() => Advanced() && Centre(0).Y == there);
        }

        await Draw(answer, OnFirst with { Center = new(300, 600) });
        Settle();
        Assert.Equal([DrawnState.ScrolledAway, DrawnState.ScrolledAway], _stage.Items.Select(i => i.State));
        Show(900, 0);
        Settle();
        Show(300, 0);
        Eventually(() => Advanced() && _stage.Items.All(i => i.State == DrawnState.Visible));
        Assert.Equal((new Pt(250, 200), new Pt(300, 300)), (Centre(0), Centre(1)));
    }

    /// <summary>A page that glides to a stop is a little further already than the latest picture says.</summary>
    [Fact]
    public void A_new_drawing_waits_for_a_picture_that_is_not_older_than_itself()
    {
        using var follower = new PageFollower(_screen.Open, _windows, _time, new InkMask());
        var drawing = Followed(OnFirst);
        follower.Want([Monitor], [Monitor.DeviceName], []);
        Show(118, 0);
        follower.Step(TimeSpan.Zero);
        _time.Advance(TimeSpan.FromMilliseconds(10));
        follower.Want([Monitor], [Monitor.DeviceName], [drawing]);
        follower.Step(TimeSpan.Zero);
        Assert.False(follower.Find(Drawing).IsKnown);
        _time.Advance(TimeSpan.FromMilliseconds(6));
        Show(120, 0);
        follower.Step(TimeSpan.Zero);
        Assert.Equal((true, new Follow(new(0, -120), FollowState.Following)), follower.Find(Drawing));

        // On a page that stands still no other picture comes.
        var next = drawing with { Id = Guid.NewGuid() };
        _time.Advance(TimeSpan.FromSeconds(1));
        follower.Want([Monitor], [Monitor.DeviceName], [drawing, next]);
        for (var i = 0; i < 8 && !follower.Find(next.Id).IsKnown; i++)
        {
            _time.Advance(TimeSpan.FromMilliseconds(5));
            follower.Step(TimeSpan.Zero);
        }

        Assert.True(follower.Find(next.Id).IsKnown);
    }

    /// <summary>Each search takes time and memory, so an answer with many drawings must not have one for each.</summary>
    [Fact]
    public void Many_drawings_share_a_few_searches()
    {
        using var follower = new PageFollower(_screen.Open, _windows, _time, new InkMask());
        var picture = Picture();
        var drawings = Enumerable.Range(0, 12).Select(i => new Followed(
            Guid.NewGuid(), Guid.Empty, picture, new(First, FirstThen, Monitor), new(200 + (i % 3 * 90), 110 + (i * 5 % 12 * 65), 60, 40), true)).ToList();
        follower.Want([Monitor], [], drawings);
        follower.Step(TimeSpan.Zero);
        _time.Advance(TimeSpan.FromMilliseconds(16));
        Show(120, 0);
        var before = follower.Searches;
        follower.Step(TimeSpan.Zero);
        Assert.InRange(follower.Searches - before, 1, 4);
        Assert.All(drawings, d => Assert.Equal(new Pt(0, -120), follower.Find(d.Id).Follow!.Value.Offset));

        // A picture in which only something else has changed needs none at all.
        before = follower.Searches;
        Show(120, 50);
        follower.Step(TimeSpan.Zero);
        Assert.Equal(before, follower.Searches);
    }

    /// <summary>The pictures themselves come from the frame source. What is made of them here is used again.</summary>
    [Fact]
    public void Following_takes_no_large_memory_for_each_picture()
    {
        using var follower = new PageFollower(_screen.Open, _windows, _time, new InkMask());
        follower.Want([Monitor], [], [Followed(OnFirst)]);
        long Scroll(int from)
        {
            long most = 0;
            for (var i = 0; i < 12; i++)
            {
                _time.Advance(TimeSpan.FromMilliseconds(16));
                Show(from + (i * 25), 0);
                var before = GC.GetAllocatedBytesForCurrentThread();
                follower.Step(TimeSpan.Zero);
                most = Math.Max(most, GC.GetAllocatedBytesForCurrentThread() - before);
                Assert.Equal(new Follow(new(0, -from - (i * 25)), FollowState.Following), follower.Find(Drawing).Follow);
            }

            return most;
        }

        Scroll(0);
        Assert.InRange(Scroll(10), 0, 200_000); // one picture of this part is 390 000 bytes
    }

    /// <summary>
    /// Pictures of the student's screen stay in memory. This looks at everything the code that handles them calls.
    /// </summary>
    [Fact]
    public void Frames_are_never_written_anywhere()
    {
        var called = new[] { typeof(PageFollower), typeof(InkMask) }
            .SelectMany(t => t.GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public).Append(t))
            .SelectMany(Uses).Distinct().ToList();
        Assert.Contains(typeof(ScrollFollower), called.Select(m => m.DeclaringType));
        Assert.DoesNotContain(called, m => (m.DeclaringType ?? m as Type)?.FullName is { } name
            && (name.StartsWith("System.IO.", StringComparison.Ordinal) || name.StartsWith("System.Net.", StringComparison.Ordinal)
                || name.StartsWith("Sarv.Core.Ai.", StringComparison.Ordinal) || name.StartsWith("Sarv.AI.", StringComparison.Ordinal)
                || name.StartsWith("System.Diagnostics.Process", StringComparison.Ordinal)));
        Assert.DoesNotContain(called, m => m.Name is "ToPng" or "get_Image" or "get_FullPng");
    }

    /// <summary>Every member that the type's methods mention, read from their compiled code.</summary>
    private static IEnumerable<MemberInfo> Uses(Type type)
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var codes = typeof(OpCodes).GetFields().Select(f => (OpCode)f.GetValue(null)!).ToDictionary(c => c.Value);
        foreach (var method in type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all)))
        {
            if (method.GetMethodBody()?.GetILAsByteArray() is not { } il)
            {
                continue;
            }

            for (var at = 0; at < il.Length;)
            {
                var code = codes[il[at] == 0xFE ? (short)((0xFE << 8) | il[at + 1]) : il[at]];
                at += code.Size;
                if (code.OperandType is OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineType or OperandType.InlineTok
                    && type.Module.ResolveMember(
                        BitConverter.ToInt32(il, at), type.GetGenericArguments(), method.IsGenericMethod ? method.GetGenericArguments() : null) is { } member)
                {
                    yield return member;
                }

                at += code.OperandType switch
                {
                    OperandType.InlineNone => 0,
                    OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                    OperandType.InlineVar => 2,
                    OperandType.InlineI8 or OperandType.InlineR => 8,
                    OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, at)),
                    _ => 4,
                };
            }
        }
    }
}

/// <summary>Windows that move, cover each other, or go to another monitor.</summary>
public sealed class PageFollowerWindowTests : TwoPages
{
    [Fact]
    public async Task Without_pictures_of_the_screen_the_window_still_counts()
    {
        _screen.CannotOpen = true;
        await Draw(Begin(), OnFirst);
        Assert.Equal(DrawnState.Visible, _stage.Items[0].State);
        _first = FirstThen with { X = 60 };
        Place();
        Eventually(() => Centre(0) == new Pt(260, 500));
        _screen.CannotOpen = false;
        Show(130, 0);
        Eventually(() => Advanced() && Centre(0) == new Pt(260, 370));
    }

    /// <summary>
    /// Pictures of the screen come later than Windows' word on where the window is. Such a picture looks like a page
    /// that scrolled the other way.
    /// </summary>
    [Fact]
    public async Task A_dragged_window_is_not_taken_for_a_scrolled_page()
    {
        await Draw(Begin(), OnFirst);
        Settle();
        for (var step = 1; step <= 10; step++)
        {
            Show(0, 0);
            _first = FirstThen with { Y = FirstThen.Y + (step * 9) };
            Place();
            Thread.Sleep(5);
            Advanced();
        }

        Show(0, 0);
        Settle();
        Assert.Equal((new Pt(250, 590), DrawnState.Visible), (Centre(0), _stage.Items[0].State));
        Assert.All(Frames, f => Assert.Equal((0d, 0d), (f.Shift.X, f.Shift.Y % 9)));
        Assert.All(Frames.Zip(Frames.Skip(1)), f => Assert.True(f.Second.Shift.Y >= f.First.Shift.Y, "It jumped back."));
    }

    /// <summary>The first look must not be into a picture from before the window moved.</summary>
    [Fact]
    public void A_new_drawing_in_a_window_that_has_just_moved_waits_for_a_picture_of_that()
    {
        using var follower = new PageFollower(_screen.Open, _windows, _time, new InkMask());
        var drawing = Followed(OnFirst);
        follower.Want([Monitor], [Monitor.DeviceName], []);
        follower.Step(TimeSpan.Zero);
        Show(70, 0);
        follower.Step(TimeSpan.Zero);
        _time.Advance(TimeSpan.FromSeconds(1));
        _first = FirstThen with { X = 30, Y = 90 };
        Place();
        follower.Want([Monitor], [Monitor.DeviceName], [drawing]);
        follower.Step(TimeSpan.Zero);
        Assert.False(follower.Find(Drawing).IsKnown);
        _time.Advance(TimeSpan.FromMilliseconds(16));
        Show(70, 0);
        follower.Step(TimeSpan.Zero);

        // No more pictures come, and that says that this one is right.
        for (var i = 0; i < 4 && !follower.Find(Drawing).IsKnown; i++)
        {
            _time.Advance(TimeSpan.FromMilliseconds(10));
            follower.Step(TimeSpan.Zero);
        }

        Assert.Equal((true, new Follow(new(0, -70), FollowState.Following)), follower.Find(Drawing));
    }

    [Fact]
    public async Task It_scrolls_on_after_the_window_was_dragged()
    {
        await Draw(Begin(), OnFirst);
        _first = FirstThen with { X = 20, Y = 80 };
        Place();
        Show(0, 0);
        Settle();
        Show(210, 0);
        Eventually(() => Advanced() && Centre(0) == new Pt(220, 320));
    }

    [Fact]
    public async Task On_a_monitor_with_another_scale_it_finds_its_spot_and_follows_there_too()
    {
        await Draw(Begin(), OnFirst);
        _first = new(1450, 60, 900, 1350);
        Place();
        Paint((_first, Enlarged(View(PageOne, 0, 0), 1.5)));
        Settle();

        // 200 and 450 px from the window's corner, times 1.5.
        Assert.Equal(DrawnState.Visible, _stage.Items[0].State);
        Near(new(1750, 735), Centre(0), 2);
        Paint((_first, Enlarged(View(PageOne, 0, 100), 1.5)));
        Eventually(() => Advanced() && Centre(0).Y < 700);
        Near(new(1750, 585), Centre(0), 2);

        _first = FirstThen;
        Place();
        Show(100, 0);
        Settle();
        Assert.Equal((new Pt(250, 400), DrawnState.Visible), (Centre(0), _stage.Items[0].State));
    }

    [Fact]
    public async Task On_a_monitor_with_another_scale_it_is_faint_when_the_page_looks_different_there()
    {
        await Draw(Begin(), OnFirst);
        _first = new(1450, 60, 900, 1350);
        Place();
        Paint((_first, Enlarged(View(OtherPage, 0, 0), 1.5)));
        Eventually(() => Advanced() && _stage.Items[0].State == DrawnState.Faint);
    }

    [Fact]
    public async Task On_a_monitor_with_another_scale_it_returns_after_it_was_scrolled_away()
    {
        await Draw(Begin(), OnFirst);
        Show(300, 0);
        Eventually(() => Advanced() && Centre(0) == new Pt(250, 200));
        Show(600, 0);
        Eventually(() => Advanced() && _stage.Items[0].State == DrawnState.ScrolledAway);
        _first = new(1450, 60, 900, 1350);
        Place();
        Paint((_first, Enlarged(View(PageOne, 0, 600), 1.5)));
        Settle();
        Assert.Equal(DrawnState.ScrolledAway, _stage.Items[0].State);
        Paint((_first, Enlarged(View(PageOne, 0, 300), 1.5)));
        Eventually(() => Advanced() && _stage.Items[0].State == DrawnState.Visible);
        Settle();
        Near(new(1750, 285), Centre(0), 3);
    }

    /// <summary>What was below the window's end in the picture is in sight now.</summary>
    [Fact]
    public async Task In_a_window_made_taller_it_is_shown_further_down()
    {
        _first = FirstThen with { Height = 500 };
        Place();
        Paint((_first, View(PageOne, 0, 300, height: 500)));
        await Draw(Begin(), OnFirst with { Center = new(250, 400) });
        _first = FirstThen;
        Place();
        Paint((_first, View(PageOne, 0, 300)));
        Settle();
        Paint((_first, View(PageOne, 0, 60)));
        Eventually(() => Advanced() && Centre(0) == new Pt(250, 640));
        Assert.Equal(DrawnState.Visible, _stage.Items[0].State);
    }

    /// <summary>The settings, for example. It shows no page, and it stands still.</summary>
    [Fact]
    public async Task Our_own_window_over_the_page_does_not_change_its_place()
    {
        await Draw(Begin(), OnFirst);
        RectD left = new(50, 60, 125, 850), right = new(325, 60, 300, 850);
        void Scroll(int y) => Paint((left, View(OtherPage, 0, 0)), (right, View(OtherPage, 0, 0)), (_first, View(PageOne, 0, y)));
        _windows.SetOurs(left, right);
        Scroll(0);
        Settle();
        Assert.Equal((new Pt(250, 500), DrawnState.Visible), (Centre(0), _stage.Items[0].State));
        Scroll(110);
        Eventually(() => Advanced() && Centre(0) == new Pt(250, 390));
        Assert.Equal(DrawnState.Visible, _stage.Items[0].State);
    }

    /// <summary>The island moves without a word, and a picture can be older than what Windows says now.</summary>
    [Fact]
    public void Our_own_window_that_moves_is_left_out_where_it_was_and_where_it_is()
    {
        using var follower = new PageFollower(_screen.Open, _windows, _time, new InkMask());
        follower.Want([Monitor], [], [Followed(OnFirst)]);
        RectD before = new(50, 60, 300, 850), now = new(350, 60, 300, 850);
        void Scroll(int y, params RectD[] ours) =>
            _screen.Show(Monitor, [.. ours.Select(o => (o, View(OtherPage, 0, 0))), (_first, View(PageOne, 0, y))]);
        _windows.SetOurs(before);
        Scroll(0, before);
        follower.Step(TimeSpan.Zero);
        Assert.Equal(new Follow(default, FollowState.Following), follower.Find(Drawing).Follow);

        // The picture still has it at its old place. What is free of both is a third of what is compared.
        _time.Advance(TimeSpan.FromMilliseconds(16));
        _windows.SetOurs(new RectD(400, 60, 300, 850));
        Scroll(90, before);
        follower.Step(TimeSpan.Zero);
        Assert.Equal(new Follow(new(0, -90), FollowState.Following), follower.Find(Drawing).Follow);
        _time.Advance(TimeSpan.FromMilliseconds(500));
        Scroll(150, new RectD(400, 60, 300, 850));
        follower.Step(TimeSpan.Zero);
        Assert.Equal(new Follow(new(0, -150), FollowState.Following), follower.Find(Drawing).Follow);
    }

    [Fact]
    public async Task Under_our_own_window_a_drawing_keeps_its_place_and_stays_clear()
    {
        await Draw(Begin(), OnFirst);
        var ours = FirstThen;
        _windows.SetOurs(ours);
        Paint((ours, View(OtherPage, 0, 0)), (_first, View(PageOne, 0, 0)));
        Settle();
        Assert.Equal((new Pt(250, 500), DrawnState.Visible), (Centre(0), _stage.Items[0].State));
        Paint((ours, View(OtherPage, 0, 300)), (_first, View(PageOne, 0, 90)));
        Settle();
        Assert.Equal((new Pt(250, 500), DrawnState.Visible), (Centre(0), _stage.Items[0].State));
        Assert.All(Frames, f => Assert.Equal(1f, f.Opacity));
        _windows.SetOurs();
        Show(90, 0);
        Eventually(() => Advanced() && Centre(0) == new Pt(250, 410) && _stage.Items[0].State == DrawnState.Visible);
    }

    /// <summary>They stand still, and there is more of them than of the page.</summary>
    [Fact]
    public async Task Windows_above_do_not_disturb_what_is_followed_below()
    {
        await Draw(Begin(), OnFirst);
        RectD left = new(50, 60, 125, 850), right = new(325, 60, 300, 850);
        void Scroll(int y) => Paint((left, View(OtherPage, 0, 0)), (right, View(OtherPage, 0, 0)), (_first, View(PageOne, 0, y)));
        _windows.Set(new(3, left, false), new(4, right, false), new(First, _first, false));
        Scroll(0);
        Settle();
        Assert.Equal(DrawnState.Visible, _stage.Items[0].State);
        Scroll(110);
        Eventually(() => Advanced() && Centre(0) == new Pt(250, 390));
        Assert.Equal(DrawnState.Visible, _stage.Items[0].State);
    }

    [Fact]
    public void An_area_is_unmoved_while_its_window_and_page_stand_where_they_stood()
    {
        var area = new RectD(200, 460, 100, 40);
        var answer = Begin();
        Eventually(() => _stage.IsUnmoved(answer, area));

        Show(40, 0);
        Eventually(() => !_stage.IsUnmoved(answer, area));
        Assert.True(_stage.IsUnmoved(answer, new(900, 460, 100, 40)), "The other window did not scroll.");
        Show(0, 0);
        Eventually(() => _stage.IsUnmoved(answer, area));

        // Moved by nothing the pixels would show yet.
        _first = FirstThen with { X = 51 };
        Place();
        Assert.False(_stage.IsUnmoved(answer, area));
        _first = FirstThen;
        _windows.Set(new(3, new(150, 400, 200, 200), false), new(First, _first, false));
        Assert.False(_stage.IsUnmoved(answer, area));
        Assert.False(_stage.IsUnmoved(Guid.NewGuid(), area));
    }
}

/// <summary>What our own ink hides.</summary>
public sealed class PageFollowerInkTests : TwoPages
{
    /// <summary>
    /// The drawings stay on the screen while the page below has moved already. Together they are more than the page
    /// itself has here, so they would win if they counted.
    /// </summary>
    [Fact]
    public async Task Our_own_ink_does_not_hold_the_drawing_in_place()
    {
        var answer = Begin();
        ScriptCommand[] shapes =
        [
            OnFirst, .. Enumerable.Range(0, 14).Select(i => new Box(new(90 + (i % 2 * 8), 120 + (i * 55), 330, 48), false, "some label " + i, null)),
        ];
        foreach (var shape in shapes)
        {
            await Draw(answer, shape);
        }

        Show(0, 0, Ink());
        Settle();
        var before = Ink();
        Show(90, 0, before);
        Eventually(() => Advanced() && Centre(0) == new Pt(250, 410));
        Assert.Equal(DrawnState.Visible, _stage.Items[0].State);
        Show(90, 0, Ink());
        Settle();
        Assert.Equal((new Pt(250, 410), DrawnState.Visible), (Centre(0), _stage.Items[0].State));
    }

    /// <summary>One is on a bar that stays at the top of the page, the other on the page itself.</summary>
    [Fact]
    public async Task Drawings_far_apart_are_followed_apart()
    {
        GrayFrame Page(int y) => WithHeader(View(PageOne, 0, y));
        Paint((_first, Page(0)));
        var answer = Begin();
        await Draw(answer, new Circle(new(250, 90), 60, 25, null, null));
        await Draw(answer, OnFirst with { Center = new(250, 880) });
        Paint((_first, Page(200)));
        Eventually(() => Advanced() && Centre(1) == new Pt(250, 680));
        Settle();
        Assert.Equal((new Pt(250, 90), DrawnState.Visible), (Centre(0), _stage.Items[0].State));
        Assert.Equal(DrawnState.Visible, _stage.Items[1].State);
    }

    /// <summary>"Click this button, then look here." One answer marks a bar that stays and the page close below it.</summary>
    [Theory]
    [InlineData(250)]
    [InlineData(400)]
    public async Task A_ring_on_a_bar_stays_when_the_same_answer_marks_the_page(int below)
    {
        GrayFrame Page(int y) => WithHeader(View(PageOne, 0, y));
        Paint((_first, Page(0)));
        var answer = Begin();
        await Draw(answer, new Circle(new(250, 90), 60, 25, null, null));
        await Draw(answer, OnFirst with { Center = new(250, 90 + below) });
        Paint((_first, Page(200)));
        Eventually(() => Advanced() && Centre(1) == new Pt(250, below - 110));
        Settle();
        Assert.Equal((new Pt(250, 90), DrawnState.Visible), (Centre(0), _stage.Items[0].State));
    }

    /// <summary>
    /// With the next question our ink is left out of every picture for a moment. A highlight must not be calculated out
    /// of a picture that never had it.
    /// </summary>
    [Fact]
    public async Task A_highlight_stays_while_the_next_question_takes_its_picture()
    {
        var paragraph = new Box(new(60, 150, 580, 700), true, null, null);
        void Look(bool tinted) => _screen.Show(Monitor, [(_first, View(PageOne, 0, 0))], tinted ? [paragraph.Rect] : null, 0.35);
        await Draw(Begin(), paragraph);
        Look(tinted: true);
        Settle();
        Assert.Equal(DrawnState.Visible, _stage.Items[0].State);
        for (var question = 0; question < 3; question++)
        {
            _stage.SetExcludedFromCapture(true);
            Advanced(0.016);
            Look(tinted: false);
            Thread.Sleep(100);
            _stage.SetExcludedFromCapture(false);
            Advanced(0.008);
            Look(tinted: false);
            Thread.Sleep(50);
            Advanced(0.016);
            Look(tinted: true);
            Settle();
        }

        Assert.Equal((new Pt(350, 500), DrawnState.Visible), (Centre(0), _stage.Items[0].State));
        Assert.All(Frames, f => Assert.Equal((default(Pt), 1f), (f.Shift, f.Opacity)));
    }

    /// <summary>The page stops just as our ink comes back, and no later picture says so.</summary>
    [Fact]
    public async Task A_highlight_follows_a_page_that_scrolled_while_a_picture_was_taken()
    {
        var word = new Box(new(150, 460, 300, 60), true, null, null);
        await Draw(Begin(), word);
        _screen.Show(Monitor, [(_first, View(PageOne, 0, 0))], [word.Rect], 0.35);
        Settle();
        _stage.SetExcludedFromCapture(true);
        Advanced(0.05);
        _stage.SetExcludedFromCapture(false);
        Advanced(0.016);
        _screen.Show(Monitor, [(_first, View(PageOne, 0, 110))], [word.Rect], 0.35);
        Eventually(() => Advanced() && Centre(0) == new Pt(300, 380));
        Assert.Equal(DrawnState.Visible, _stage.Items[0].State);
    }

    /// <summary>
    /// The colour of a highlight lies on everything it marks. Were that simply left out, only the page around it could
    /// tell where it belongs, and it would leave the bar with the page.
    /// </summary>
    [Theory]
    [InlineData(40)]
    [InlineData(300)]
    public async Task A_highlight_on_a_bar_that_stays_does_not_leave_with_the_page(int by)
    {
        var bar = new Box(new(150, 60, 300, 60), true, null, null);
        void Scroll(int y, bool tinted) => _screen.Show(
            Monitor, [(_first, WithHeader(View(PageOne, 0, y)))], tinted ? [bar.Rect] : null, 0.35);
        Scroll(0, tinted: false);
        await Draw(Begin(), bar);
        Scroll(0, tinted: true);
        Settle();
        Scroll(by, tinted: true);
        Settle();
        Assert.Equal((new Pt(300, 90), DrawnState.Visible), (Centre(0), _stage.Items[0].State));
    }

    [Fact]
    public async Task A_highlight_on_the_page_goes_with_the_page()
    {
        var word = new Box(new(150, 460, 300, 60), true, null, null);
        await Draw(Begin(), word);
        _screen.Show(Monitor, [(_first, View(PageOne, 0, 0))], [word.Rect], 0.35);
        Settle();
        _screen.Show(Monitor, [(_first, View(PageOne, 0, 110))], [word.Rect], 0.35);
        Eventually(() => Advanced() && Centre(0) == new Pt(300, 380));
        _screen.Show(Monitor, [(_first, View(PageOne, 0, 110))], [word.Rect with { Y = 350 }], 0.35);
        Settle();
        Assert.Equal((new Pt(300, 380), DrawnState.Visible), (Centre(0), _stage.Items[0].State));
    }

    [Fact]
    public async Task Our_own_ink_does_not_count_as_moved()
    {
        var answer = Begin();
        await Draw(answer, new Box(new(195, 455, 110, 50), false, null, null));
        Show(0, 0, Ink());
        Settle();
        Assert.True(_stage.IsUnmoved(answer, new(200, 460, 100, 40)));
    }
}
