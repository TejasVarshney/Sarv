using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.Wave;
using Sarv.Core.Speaking;
using Sarv.Fakes;
using Sarv.Windows.Sound;
using Windows.Media.SpeechSynthesis;

namespace Sarv.Windows.Tests;

/// <summary>With Windows' own voices, and a stand-in for the loudspeaker: nothing is heard.</summary>
public class SpeakerTests
{
    private static readonly SpeakingOptions Normal = new(null, null, 1);

    private static CancellationToken Stop => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_sentence_is_played_in_full()
    {
        var output = new FakeOutput();
        using var speaker = SpeakerWith(output);
        using var sentence = await speaker.PrepareAsync("This is the nucleus.", Normal, Stop);
        Assert.InRange(sentence.Length, TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(4));

        var playing = sentence.PlayAsync(() => { }, Stop);
        await output.Opened();
        output.PlayAll();
        await playing;
        Assert.True(output.IsOff);

        // Windows stops up to 35 ms before the last of it was heard, so silence follows.
        Assert.InRange(output.Played - sentence.Length, TimeSpan.FromMilliseconds(40), TimeSpan.FromMilliseconds(100));
        Assert.All(output.Heard.TakeLast(1000), b => Assert.Equal(0, b));
    }

    /// <summary>Opening it takes 300 ms, which would be heard as a gap before every sentence.</summary>
    [Fact]
    public async Task The_loudspeaker_is_got_ready_with_the_first_sentence_and_let_go_after_the_last()
    {
        var (time, log) = (new ManualTime(), new CallLog());
        using var speaker = new Speaker(_ => throw new InvalidOperationException(), _ => new Ready(log), time);
        using var first = await speaker.PrepareAsync("One.", Normal, Stop);
        Assert.True(SpinWait.SpinUntil(() => log.Calls.Count == 1, 2000));
        time.Advance(TimeSpan.FromSeconds(15));
        using var second = await speaker.PrepareAsync("Two.", Normal, Stop);
        time.Advance(TimeSpan.FromSeconds(15));
        Assert.Equal(["ready"], log.Calls);
        time.Advance(TimeSpan.FromSeconds(5));
        Assert.True(SpinWait.SpinUntil(() => log.Calls.Count == 2, 2000));
    }

    [Fact]
    public void The_loudspeaker_can_be_got_ready_before_any_sentence()
    {
        var (time, log) = (new ManualTime(), new CallLog());
        using var speaker = new Speaker(_ => throw new InvalidOperationException(), _ => new Ready(log), time);
        speaker.Prepare();
        Assert.True(SpinWait.SpinUntil(() => log.Calls.Count == 1, 2000));
        time.Advance(TimeSpan.FromSeconds(20));
        Assert.True(SpinWait.SpinUntil(() => log.Calls.Count == 2, 2000));
    }

    [Fact]
    public async Task Started_comes_when_sound_begins()
    {
        var output = new FakeOutput();
        using var speaker = SpeakerWith(output);
        using var sentence = await speaker.PrepareAsync("This is the nucleus.", Normal, Stop);
        var started = 0;
        var playing = sentence.PlayAsync(() => started++, Stop);
        await output.Opened();
        output.PlayPiece();
        Assert.Equal(0, started);

        // The device asks for more only once it is playing what it has.
        output.PlayPiece();
        Assert.Equal(1, started);
        output.PlayAll();
        await playing;
        Assert.Equal(1, started);
    }

    [Fact]
    public async Task Cancelling_is_silent_within_50_ms()
    {
        var output = new FakeOutput();
        using var speaker = SpeakerWith(output);
        using var sentence = await speaker.PrepareAsync("This is the nucleus.", Normal, Stop);
        using var quiet = new CancellationTokenSource();
        var playing = sentence.PlayAsync(() => { }, quiet.Token);
        await output.Opened();
        output.PlayPiece();
        var clock = Stopwatch.StartNew();
        await quiet.CancelAsync();
        Assert.True(SpinWait.SpinUntil(() => output.IsOff, 1000));
        Assert.True(clock.ElapsedMilliseconds < 50, $"{clock.ElapsedMilliseconds} ms");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => playing);
    }

    [Fact]
    public async Task Cancelling_while_the_device_opens_plays_nothing()
    {
        var opening = new TaskCompletionSource<ISoundOutput>();

        // Or the rest of this test could run inside the opening, and wait for its own end.
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var speaker = SpeakerWith(() =>
        {
            asked.SetResult();
            return opening.Task;
        });
        using var sentence = await speaker.PrepareAsync("This is the nucleus.", Normal, Stop);
        using var quiet = new CancellationTokenSource();
        var playing = sentence.PlayAsync(() => { }, quiet.Token);
        await asked.Task;
        await quiet.CancelAsync();
        var output = new FakeOutput();
        opening.SetResult(output);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => playing);
        Assert.True(SpinWait.SpinUntil(() => output.IsOff, 1000));
        Assert.False(output.IsStarted);
    }

    [Fact]
    public async Task The_output_device_changing_goes_on_with_the_new_one()
    {
        var (headset, laptop) = (new FakeOutput(), new FakeOutput());
        using var speaker = SpeakerWith(headset, laptop);
        using var sentence = await speaker.PrepareAsync("This is the nucleus.", Normal, Stop);
        var started = 0;
        var playing = sentence.PlayAsync(() => started++, Stop);
        await headset.Opened();
        for (var i = 0; i < 5; i++)
        {
            headset.PlayPiece();
        }

        headset.Vanish();
        await laptop.Opened();
        laptop.PlayAll();
        await playing;
        Assert.Equal(1, started);

        // What the headset still held back is said again rather than lost.
        var both = headset.Played + laptop.Played;
        Assert.InRange(both, sentence.Length, sentence.Length + TimeSpan.FromMilliseconds(300));
    }

    [Fact]
    public async Task Without_any_output_device_playing_fails_instead_of_waiting()
    {
        using var speaker = SpeakerWith(() => throw Marshal.GetExceptionForHR(unchecked((int)0x80070490))!);
        using var sentence = await speaker.PrepareAsync("This is the nucleus.", Normal, Stop);
        var clock = Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<Exception>(() => sentence.PlayAsync(() => Assert.Fail("nothing is heard"), Stop));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(3), $"{clock.Elapsed}");
    }

    [Theory]
    [InlineData(2, 0.4, 0.7)]
    [InlineData(1000, 0.05, 0.5)]
    [InlineData(0, 1.4, 2.5)]
    [InlineData(double.NaN, 0.99, 1.01)]
    public async Task Speed_changes_the_length_and_never_fails(double speed, double least, double most)
    {
        using var speaker = SpeakerWith();
        using var normal = await speaker.PrepareAsync("This is the nucleus of the cell.", Normal, Stop);
        using var other = await speaker.PrepareAsync("This is the nucleus of the cell.", Normal with { Speed = speed }, Stop);
        Assert.InRange(other.Length / normal.Length, least, most);
    }

    [Fact]
    public void It_knows_what_the_installed_voices_can_read()
    {
        using var speaker = SpeakerWith();
        Assert.Equal(SpeechSynthesizer.AllVoices.Count, speaker.Voices.Count);
        Assert.Equal(speaker.Voices.Any(v => v.Language.StartsWith("hi", StringComparison.Ordinal)), speaker.CanSpeak("यह केंद्रक है।"));
        Assert.Equal(speaker.Voices.Any(v => v.Language.StartsWith("en", StringComparison.Ordinal)), speaker.CanSpeak("This is it."));
    }

    [Fact]
    public async Task Hindi_is_spoken_by_Kokoro_and_English_goes_on_with_Windows_when_Kokoro_fails()
    {
        using var folder = new KokoroVoicesTests.Folder("af_heart", "hf_alpha");
        var model = new KokoroVoicesTests.Model();
        using var speaker = new Speaker(_ => throw new InvalidOperationException(), _ => throw new InvalidOperationException(), TimeProvider.System,
            new(() => folder.Path, TimeProvider.System, _ => model));
        Assert.True(speaker.CanSpeak("यह केंद्रक है।"));
        using (await speaker.PrepareAsync("यह केंद्रक है।", Normal, Stop))
        {
            Assert.Equal(["hf_alpha: यह केंद्रक है।"], model.Said);
        }

        model.IsBroken = true;
        using var sentence = await speaker.PrepareAsync("This is the nucleus.", Normal, Stop);
        Assert.InRange(sentence.Length, TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(4));
    }

    /// <summary>Setting it up takes 120 ms, and a sentence 300. The one is done while the other goes on.</summary>
    [Fact]
    public async Task The_loudspeaker_is_set_up_while_the_voice_makes_the_sentence()
    {
        using var folder = new KokoroVoicesTests.Folder("af_heart");
        var (time, setUp, outputs) = (new ManualTime(), new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously), new List<FakeOutput>());
        var model = new KokoroVoicesTests.Model { Before = () => Assert.True(setUp.Task.Wait(5000)) };
        Task<ISoundOutput> Open()
        {
            outputs.Add(new());
            setUp.TrySetResult();
            return Task.FromResult<ISoundOutput>(outputs[^1]);
        }

        using var speaker = new Speaker(_ => Open(), _ => throw new InvalidOperationException(), time, new(() => folder.Path, time, _ => model));
        using var first = await speaker.PrepareAsync("One.", Normal, Stop);
        var playing = first.PlayAsync(() => { }, Stop);
        await outputs[0].Opened();
        outputs[0].PlayAll();
        await playing;
        Assert.Single(outputs);

        // One that nobody used is not kept for ever.
        using var second = await speaker.PrepareAsync("Two.", Normal, Stop);
        Assert.Equal(2, outputs.Count);
        time.Advance(TimeSpan.FromSeconds(20));
        Assert.True(SpinWait.SpinUntil(() => outputs[1].IsOff, 2000));
    }

    private static Speaker SpeakerWith(params FakeOutput[] outputs)
    {
        var next = 0;
        return SpeakerWith(() => Task.FromResult<ISoundOutput>(outputs[next++]));
    }

    private static Speaker SpeakerWith(Func<Task<ISoundOutput>> open) => new(_ => open(), _ => throw new InvalidOperationException(), TimeProvider.System);

    private sealed class Ready : IDisposable
    {
        private readonly CallLog _log;

        public Ready(CallLog log)
        {
            _log = log;
            log.Add("ready");
        }

        public void Dispose() => _log.Add("let go");
    }

    private sealed class FakeOutput : ISoundOutput
    {
        private readonly TaskCompletionSource _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly byte[] _piece = new byte[3200];
        private IWaveProvider? _sound;
        private long _bytes;

        public event Action<Exception?>? Stopped;

        public bool IsOff { get; private set; }

        public List<byte> Heard { get; } = [];

        public bool IsStarted => _sound is not null;

        public TimeSpan Played => TimeSpan.FromSeconds((double)_bytes / _sound!.WaveFormat.AverageBytesPerSecond);

        public Task Opened() => _opened.Task.WaitAsync(TimeSpan.FromSeconds(5));

        public void Start(IWaveProvider sound)
        {
            _sound = sound;
            _opened.SetResult();
        }

        public int PlayPiece()
        {
            var read = _sound!.Read(_piece);
            _bytes += read;
            Heard.AddRange(_piece[..read]);
            return read;
        }

        public void PlayAll()
        {
            while (PlayPiece() > 0)
            {
            }

            Stopped?.Invoke(null);
        }

        public void Vanish() => Stopped?.Invoke(Marshal.GetExceptionForHR(unchecked((int)0x88890004)));

        public void Dispose() => IsOff = true;
    }
}
