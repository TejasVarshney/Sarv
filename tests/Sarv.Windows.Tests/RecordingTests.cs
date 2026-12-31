using System.Diagnostics;
using System.Runtime.InteropServices;
using Sarv.Core.Listening;
using Sarv.Fakes;
using Sarv.Windows.Sound;

namespace Sarv.Windows.Tests;

/// <summary>Against a stand-in for the microphone. The real one is only opened by the proof command.</summary>
public class RecordingTests
{
    private static CancellationToken Stop => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Sound_comes_back_as_16_kHz_mono()
    {
        var device = new FakeDevice();
        var recording = await Start(device);
        device.Hear([0, 16384, -32768]);
        device.Hear([8192]);
        var heard = await recording.StopAsync();
        Assert.Equal([0f, 0.5f, -1f, 0.25f], heard);
        Assert.True(device.IsOff);
        Assert.Equal((16_000, 1, 16), (Microphone.Format.SampleRate, Microphone.Format.Channels, Microphone.Format.BitsPerSample));
    }

    [Fact]
    public async Task Stopping_keeps_the_last_buffer()
    {
        var device = new FakeDevice();
        var recording = await Start(device);
        device.Hear([1000]);
        var stopping = recording.StopAsync();

        // What was said before the key went up arrives a little later.
        await Task.Delay(40, Stop);
        Assert.False(device.IsOff);
        device.Hear([2000], heardUntil: Now - TimeSpan.FromMilliseconds(60));
        await Task.Delay(20, Stop);
        Assert.False(stopping.IsCompleted);
        device.Hear([3000]);
        Assert.Equal(3, (await stopping).Length);
        Assert.True(device.IsOff);
    }

    [Fact]
    public async Task Stopping_does_not_wait_for_a_silent_device()
    {
        var recording = await Start(new FakeDevice());
        var clock = Stopwatch.StartNew();
        Assert.Empty(await recording.StopAsync());
        Assert.True(clock.ElapsedMilliseconds < 1000, $"{clock.ElapsedMilliseconds} ms");
    }

    [Fact]
    public async Task Level_is_0_for_silence_and_near_1_for_loud()
    {
        var device = new FakeDevice();
        await using var recording = await Start(device);
        var levels = new List<float>();
        recording.Level += levels.Add;

        device.Hear(new short[16_000]);
        Assert.InRange(levels.Count, 28, 32);
        Assert.All(levels, l => Assert.Equal(0, l));

        levels.Clear();
        device.Hear([.. Enumerable.Range(0, 16_000).Select(i => (short)(i % 2 == 0 ? 30_000 : -30_000))]);
        Assert.All(levels.Skip(1), l => Assert.InRange(l, 0.95f, 1));

        // -25 dB is halfway.
        levels.Clear();
        device.Hear([.. Enumerable.Range(0, 16_000).Select(i => (short)(i % 2 == 0 ? 1843 : -1843))]);
        Assert.All(levels.Skip(1), l => Assert.InRange(l, 0.48f, 0.52f));
    }

    [Fact]
    public async Task A_device_that_vanishes_ends_the_recording_with_what_was_heard()
    {
        var device = new FakeDevice();
        var recording = await Start(device);
        device.Hear([1, 2, 3]);
        device.Vanish();
        Assert.Equal(3, (await recording.StopAsync()).Length);
        Assert.True(device.IsOff);
    }

    [Fact]
    public async Task A_device_that_vanishes_before_any_sound_is_a_problem()
    {
        var device = new FakeDevice();
        var recording = await Start(device);
        device.Vanish();
        var e = await Assert.ThrowsAsync<MicrophoneUnavailableException>(recording.StopAsync);
        Assert.Equal(MicrophoneProblem.NoneConnected, e.Problem);
    }

    [Fact]
    public async Task Disposing_without_stopping_turns_the_microphone_off()
    {
        var device = new FakeDevice();
        var recording = await Start(device);
        await recording.DisposeAsync();
        Assert.True(device.IsOff);
        await recording.DisposeAsync();
    }

    [Fact]
    public async Task Recording_ends_by_itself_after_2_minutes()
    {
        var device = new FakeDevice();
        var recording = await Start(device);
        for (var second = 0; second < 125; second++)
        {
            device.Hear(new short[16_000]);
        }

        Assert.True(SpinWait.SpinUntil(() => device.IsOff, 2000), "the microphone is still on");
        Assert.Equal(120 * 16_000, (await recording.StopAsync()).Length);
    }

    [Theory]
    [InlineData(0x80070490, MicrophoneProblem.NoneConnected)]
    [InlineData(0x80070002, MicrophoneProblem.NoneConnected)]
    [InlineData(0x88890004, MicrophoneProblem.NoneConnected)]
    [InlineData(0x80070005, MicrophoneProblem.BlockedByWindows)]
    [InlineData(0x8889000A, MicrophoneProblem.InUse)]
    [InlineData(0x80004005, MicrophoneProblem.Unknown)]
    public async Task Failures_say_what_is_wrong(uint hresult, MicrophoneProblem problem)
    {
        var microphone = new Microphone(_ => throw Marshal.GetExceptionForHR(unchecked((int)hresult))!);
        var e = await Assert.ThrowsAsync<MicrophoneUnavailableException>(() => microphone.StartAsync(null, Stop));
        Assert.Equal(problem, e.Problem);
    }

    /// <summary>Whatever goes wrong, it must not stay on.</summary>
    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(NotSupportedException))]
    [InlineData(typeof(InvalidCastException))]
    public async Task Failing_to_start_lets_the_device_go(Type fault)
    {
        var device = new FakeDevice { Fault = (Exception)Activator.CreateInstance(fault)! };
        await Assert.ThrowsAsync<MicrophoneUnavailableException>(() => Start(device));
        Assert.True(device.IsOff);
    }

    [Fact]
    public async Task A_chosen_microphone_that_is_gone_gives_way_to_the_default_one()
    {
        var device = new FakeDevice();
        var asked = new List<string?>();
        var microphone = new Microphone(id =>
        {
            asked.Add(id);
            return id is null ? Task.FromResult<ISoundSource>(device) : throw Marshal.GetExceptionForHR(unchecked((int)0x80070490))!;
        });
        await using var recording = await microphone.StartAsync("unplugged", Stop);
        Assert.Equal(["unplugged", null], asked);
    }

    [Fact]
    public async Task Letting_go_of_the_key_while_it_opens_turns_it_off_again()
    {
        var device = new FakeDevice();
        var opened = new TaskCompletionSource<ISoundSource>();
        var opening = new TaskCompletionSource();
        using var letGo = new CancellationTokenSource();
        var starting = new Microphone(_ =>
        {
            opening.SetResult();
            return opened.Task;
        }).StartAsync(null, letGo.Token);
        await opening.Task;
        await letGo.CancelAsync();
        opened.SetResult(device);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => starting);
        Assert.True(SpinWait.SpinUntil(() => device.IsOff, 2000), "the microphone is still on");
    }

    /// <summary>The keys are also the start of many shortcuts, so most of the time nobody wants to talk.</summary>
    [Fact]
    public void Preparing_holds_the_device_for_1_second_and_does_not_wait()
    {
        var (time, held) = (new ManualTime(), new Holds());
        var microphone = new Microphone(_ => throw new InvalidOperationException("preparing must not listen"), held.Open, time);
        microphone.Prepare(null);
        held.Allow();
        Assert.True(SpinWait.SpinUntil(() => held.Log.Count == 1, 2000));

        // The keys pressed again and again.
        for (var i = 0; i < 3; i++)
        {
            time.Advance(TimeSpan.FromSeconds(0.9));
            microphone.Prepare(null);
        }

        Assert.Equal(["open "], held.Log);
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.True(SpinWait.SpinUntil(() => held.Log.Count == 2, 2000));
        Assert.Equal(["open ", "closed "], held.Log);

        microphone.Prepare("usb");
        Assert.True(SpinWait.SpinUntil(() => held.Log.Count == 3, 2000));
        Assert.Equal("open usb", held.Log[^1]);
    }

    [Theory]
    [InlineData(0x80070490)]
    [InlineData(0x80004005)]
    [InlineData(0x80131501)]
    public void Preparing_without_a_microphone_is_no_problem(uint hresult)
    {
        var (time, tried) = (new ManualTime(), 0);
        var microphone = new Microphone(_ => throw new InvalidOperationException(), _ =>
        {
            Interlocked.Increment(ref tried);
            throw Marshal.GetExceptionForHR(unchecked((int)hresult))!;
        }, time);
        microphone.Prepare(null);
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref tried) == 1, 2000));
        time.Advance(TimeSpan.FromSeconds(3));
        Assert.True(SpinWait.SpinUntil(() =>
        {
            microphone.Prepare(null);
            return Volatile.Read(ref tried) == 2;
        }, 2000));
    }

    [Fact]
    public async Task Starting_while_it_is_being_prepared_waits_for_that_instead_of_opening_a_second()
    {
        var (held, device, opened) = (new Holds(), new FakeDevice(), 0);
        var microphone = new Microphone(_ =>
        {
            opened++;
            Assert.Equal(["open "], held.Log);
            return Task.FromResult<ISoundSource>(device);
        }, held.Open, new ManualTime());
        microphone.Prepare(null);
        var starting = microphone.StartAsync(null, Stop);
        await Task.Delay(50, Stop);
        Assert.Equal(0, opened);
        held.Allow();
        await using var recording = await starting.WaitAsync(TimeSpan.FromSeconds(2), Stop);
        Assert.Equal(1, opened);
    }

    [Fact]
    public async Task Another_microphone_chosen_since_is_opened_at_once()
    {
        var (held, device, asked) = (new Holds(), new FakeDevice(), "");
        var microphone = new Microphone(id =>
        {
            asked = id;
            return Task.FromResult<ISoundSource>(device);
        }, held.Open, new ManualTime());
        microphone.Prepare("old");
        await using var recording = await microphone.StartAsync("new", Stop).WaitAsync(TimeSpan.FromSeconds(2), Stop);
        Assert.Equal("new", asked);
        held.Allow();
    }

    [Fact]
    public async Task A_driver_that_hangs_is_asked_once_and_does_not_hold_up_starting_for_long()
    {
        var (time, tried, device) = (new ManualTime(), 0, new FakeDevice());
        using var never = new ManualResetEventSlim();
        var microphone = new Microphone(_ => Task.FromResult<ISoundSource>(device), _ =>
        {
            Interlocked.Increment(ref tried);
            never.Wait();
            throw new InvalidOperationException();
        }, time);
        for (var i = 0; i < 20; i++)
        {
            var clock = Stopwatch.StartNew();
            microphone.Prepare(null);
            Assert.True(clock.ElapsedMilliseconds < 50, $"{clock.ElapsedMilliseconds} ms");
            time.Advance(TimeSpan.FromSeconds(2));
        }

        await Task.Delay(50, Stop);
        Assert.Equal(1, Volatile.Read(ref tried));

        microphone.Prepare(null);
        var starting = microphone.StartAsync(null, Stop);
        await Task.Delay(50, Stop);
        time.Advance(TimeSpan.FromSeconds(1));
        await using var recording = await starting.WaitAsync(TimeSpan.FromSeconds(2), Stop);
        never.Set();
    }

    [Fact]
    public async Task A_prepared_microphone_that_vanished_gives_way_to_the_default_one()
    {
        var (held, device) = (new Holds(), new FakeDevice());
        held.Allow();
        var microphone = new Microphone(
            id => id is null ? Task.FromResult<ISoundSource>(device) : throw Marshal.GetExceptionForHR(unchecked((int)0x88890004))!, held.Open, new ManualTime());
        microphone.Prepare("usb");
        await using var recording = await microphone.StartAsync("usb", Stop);
        Assert.False(device.IsOff);
    }

    /// <summary>Opening one can switch the headset to call quality, and spoil what the student is listening to.</summary>
    [Theory]
    [InlineData("BTHENUM", true)]
    [InlineData("BTHHFENUM", true)]
    [InlineData("BTHLEENUM", true)]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("USB", false)]
    [InlineData("HDAUDIO", false)]
    [InlineData("INTELAUDIO", false)]
    public void A_Bluetooth_microphone_or_an_unknown_one_is_not_prepared(string? connection, bool expected) =>
        Assert.Equal(expected, WasapiSource.MayBeBluetooth(connection));

    private static TimeSpan Now => Stopwatch.GetElapsedTime(0);

    private static Task<IRecording> Start(FakeDevice device) => new Microphone(_ => Task.FromResult<ISoundSource>(device)).StartAsync(null, Stop);

    private sealed class Holds
    {
        private readonly ManualResetEventSlim _mayOpen = new();
        private readonly List<string> _log = [];

        public IReadOnlyList<string> Log
        {
            get
            {
                lock (_log)
                {
                    return [.. _log];
                }
            }
        }

        public void Allow() => _mayOpen.Set();

        public IDisposable Open(string? id)
        {
            _mayOpen.Wait();
            Add($"open {id}");
            return new Hold(() => Add($"closed {id}"));
        }

        private void Add(string line)
        {
            lock (_log)
            {
                _log.Add(line);
            }
        }

        private sealed record Hold(Action Close) : IDisposable
        {
            public void Dispose() => Close();
        }
    }

    private sealed class FakeDevice : ISoundSource
    {
        private bool _started;

        public event SoundHeard? Heard;

        public event Action<Exception?>? Ended;

        public bool IsOff { get; private set; }

        public Exception? Fault { get; init; }

        public void Start()
        {
            _started = Fault is null ? true : throw Fault;
        }

        public void Hear(short[] samples, TimeSpan? heardUntil = null)
        {
            Assert.True(_started);
            Heard?.Invoke(samples, heardUntil ?? Now + TimeSpan.FromMilliseconds(1));
        }

        public void Vanish() => Ended?.Invoke(Marshal.GetExceptionForHR(unchecked((int)0x88890004)));

        public void Dispose() => IsOff = true;
    }
}
