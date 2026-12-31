using Sarv.Core.Listening;
using Sarv.Core.Settings;
using Sarv.Fakes;
using Sarv.Windows.Sound;

namespace Sarv.Windows.Tests;

public sealed class SpeechModelHostTests : IAsyncDisposable
{
    private readonly ManualTime _time = new();
    private readonly FakeSettings _settings = new();
    private readonly List<FakeModel> _loaded = [];
    private readonly HashSet<SpeechModel> _missing = [];
    private readonly SpeechModelHost _host;

    public SpeechModelHostTests() => _host = new SpeechModelHost(
        model => _missing.Contains(model) ? null : model.ToString(),
        _settings,
        _time,
        file =>
        {
            var model = new FakeModel(file);
            _loaded.Add(model);
            return model;
        });

    private static CancellationToken Stop => TestContext.Current.CancellationToken;

    private static float[] Sound => [0.5f];

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task Loaded_once_for_many_warm_ups()
    {
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => _host.WarmUpAsync(Stop)));
        await _host.WarmUpAsync(Stop);
        Assert.Equal("Exact: heard", await _host.TranscribeAsync(Sound, Stop));
        Assert.Equal(1, Assert.Single(_loaded).WarmUps);
    }

    [Fact]
    public async Task Released_after_10_idle_minutes_and_loaded_again()
    {
        await _host.WarmUpAsync(Stop);
        _time.Advance(TimeSpan.FromMinutes(9));
        await _host.TranscribeAsync(Sound, Stop);
        _time.Advance(TimeSpan.FromMinutes(9.9));
        Assert.False(_loaded[0].IsReleased);
        _time.Advance(TimeSpan.FromMinutes(0.2));
        Assert.True(SpinWait.SpinUntil(() => _loaded[0].IsReleased, 2000));

        Assert.Equal("Exact: heard", await _host.TranscribeAsync(Sound, Stop));
        Assert.Equal(2, _loaded.Count);
    }

    [Fact]
    public async Task Never_released_during_a_transcription()
    {
        await _host.WarmUpAsync(Stop);
        _loaded[0].Hold = new TaskCompletionSource();
        var reading = _host.TranscribeAsync(Sound, Stop);
        _time.Advance(TimeSpan.FromMinutes(30));
        Assert.False(_loaded[0].IsReleased);
        _loaded[0].Hold!.SetResult();
        await reading;
        _time.Advance(TimeSpan.FromMinutes(10));
        Assert.True(SpinWait.SpinUntil(() => _loaded[0].IsReleased, 2000));
    }

    [Fact]
    public async Task Another_model_in_settings_is_used_from_the_next_sentence()
    {
        await _host.WarmUpAsync(Stop);
        _loaded[0].Hold = new TaskCompletionSource();
        var reading = _host.TranscribeAsync(Sound, Stop);
        _settings.Save(_settings.Current with { SpeechModel = SpeechModel.Fast });
        Assert.Equal("Fast: heard", await _host.TranscribeAsync(Sound, Stop));
        Assert.False(_loaded[0].IsReleased);
        _loaded[0].Hold!.SetResult();
        Assert.Equal("Exact: heard", await reading);
        Assert.True(SpinWait.SpinUntil(() => _loaded[0].IsReleased, 2000));
        Assert.False(_loaded[1].IsReleased);
    }

    [Fact]
    public async Task A_missing_file_is_said_and_used_as_soon_as_it_is_there()
    {
        _missing.Add(SpeechModel.Exact);
        Assert.True(_host.IsMissing);
        var e = await Assert.ThrowsAsync<SpeechModelMissingException>(() => _host.WarmUpAsync(Stop));
        Assert.Contains("ggml-large-v3-turbo-q5_0.bin", e.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<SpeechModelMissingException>(() => _host.TranscribeAsync(Sound, Stop));

        _missing.Clear();
        Assert.False(_host.IsMissing);
        await _host.WarmUpAsync(Stop);
    }

    [Fact]
    public async Task A_model_that_fails_to_load_is_tried_again()
    {
        var tries = 0;
        await using var host = new SpeechModelHost(_ => "file", _settings, _time, file => new FakeModel(file) { Fails = ++tries == 1 });
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.WarmUpAsync(Stop));
        await host.WarmUpAsync(Stop);
        Assert.Equal(2, tries);
    }

    [Fact]
    public async Task Giving_up_a_warm_up_does_not_undo_it()
    {
        using var stop = new CancellationTokenSource();
        await using var host = new SpeechModelHost(_ => "file", _settings, _time, file =>
        {
            _loaded.Add(new FakeModel(file) { Hold = new TaskCompletionSource() });
            return _loaded[^1];
        });
        var first = host.WarmUpAsync(stop.Token);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        var second = host.WarmUpAsync(Stop);
        _loaded[0].Hold!.SetResult();
        await second;
        Assert.Equal(1, Assert.Single(_loaded).WarmUps);
    }

    private sealed class FakeModel(string file) : ISpeechRecognizer
    {
        public int WarmUps { get; private set; }

        public bool IsReleased { get; private set; }

        public bool Fails { get; init; }

        public TaskCompletionSource? Hold { get; set; }

        public async Task WarmUpAsync(CancellationToken ct)
        {
            WarmUps++;
            await (Hold?.Task ?? Task.CompletedTask).WaitAsync(ct);
            if (Fails)
            {
                throw new InvalidOperationException("The file is damaged.");
            }
        }

        public async Task<string> TranscribeAsync(ReadOnlyMemory<float> mono16k, CancellationToken ct)
        {
            await (Hold?.Task ?? Task.CompletedTask).WaitAsync(ct);
            Assert.False(IsReleased);
            return $"{file}: heard";
        }

        public ValueTask DisposeAsync()
        {
            IsReleased = true;
            return default;
        }
    }
}
