using Sarv.Core.Listening;
using Sarv.Core.Settings;

namespace Sarv.Windows.Sound;

/// <summary>
/// Loads the speech model the student chose when it is needed, and lets go of it after 10 minutes without a question,
/// because it takes much of the graphics card's memory.
/// </summary>
public sealed class SpeechModelHost : ISpeechRecognizer
{
    private static readonly TimeSpan IdleFor = TimeSpan.FromMinutes(10);

    private readonly object _gate = new();
    private readonly Func<SpeechModel, string?> _findFile;
    private readonly ISettingsStore _settings;
    private readonly Func<string, ISpeechRecognizer> _load;
    private readonly ITimer _idle;
    private Loaded? _current;
    private bool _disposed;

    /// <param name="findFile">Where the model's file is, or null when it is not on this PC. See <see cref="FileName"/>.</param>
    public SpeechModelHost(Func<SpeechModel, string?> findFile, ISettingsStore settings, TimeProvider time)
        : this(findFile, settings, time, file => new WhisperRecognizer(file))
    {
    }

    internal SpeechModelHost(Func<SpeechModel, string?> findFile, ISettingsStore settings, TimeProvider time, Func<string, ISpeechRecognizer> load)
    {
        (_findFile, _settings, _load) = (findFile, settings, load);
        _idle = time.CreateTimer(_ => ReleaseIdle(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Whether the chosen model still has to be downloaded.</summary>
    public bool IsMissing => _findFile(_settings.Current.SpeechModel) is null;

    public static string FileName(SpeechModel model) => model == SpeechModel.Fast ? "ggml-small-q5_1.bin" : "ggml-large-v3-turbo-q5_0.bin";

    public async Task WarmUpAsync(CancellationToken ct)
    {
        var model = Use();
        try
        {
            // It goes on when this caller gives up: the next question needs it as well.
            await model.WarmUp.Value.WaitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            Leave(model);
        }
    }

    public async Task<string> TranscribeAsync(ReadOnlyMemory<float> mono16k, CancellationToken ct)
    {
        var model = Use();
        try
        {
            return await model.Recognizer.TranscribeAsync(mono16k, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Drop(model);
            throw;
        }
        finally
        {
            Leave(model);
        }
    }

    public async ValueTask DisposeAsync()
    {
        Loaded? last;
        lock (_gate)
        {
            _disposed = true;
            last = _current is { Users: 0 } ? _current : null;
            _current = null;
        }

        await _idle.DisposeAsync().ConfigureAwait(false);
        if (last is not null)
        {
            await last.Recognizer.DisposeAsync().ConfigureAwait(false);
        }
    }

    private Loaded Use()
    {
        Loaded? old = null;
        try
        {
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                var wanted = _settings.Current.SpeechModel;
                if (_current?.Model != wanted)
                {
                    var file = _findFile(wanted) ?? throw new SpeechModelMissingException(FileName(wanted));
                    old = _current;
                    _current = new Loaded(wanted, _load(file), WarmUpOnceAsync);
                }

                _current.Users++;
                return _current;
            }
        }
        finally
        {
            ReleaseIfUnused(old);
        }
    }

    private async Task WarmUpOnceAsync(Loaded model)
    {
        lock (_gate)
        {
            model.Users++;
        }

        try
        {
            await model.Recognizer.WarmUpAsync(default).ConfigureAwait(false);
        }
        catch
        {
            Drop(model);
            throw;
        }
        finally
        {
            Leave(model);
        }
    }

    private void Leave(Loaded model)
    {
        lock (_gate)
        {
            model.Users--;
            if (model == _current && !_disposed)
            {
                _idle.Change(IdleFor, Timeout.InfiniteTimeSpan);
                return;
            }
        }

        ReleaseIfUnused(model);
    }

    /// <summary>The next question loads it anew.</summary>
    private void Drop(Loaded model)
    {
        lock (_gate)
        {
            _current = _current == model ? null : _current;
        }
    }

    private void ReleaseIdle()
    {
        Loaded? idle;
        lock (_gate)
        {
            idle = _current is { Users: 0 } ? _current : null;
            _current = idle is null ? _current : null;
        }

        ReleaseIfUnused(idle);
    }

    /// <param name="model">One that is no longer the current one.</param>
    private void ReleaseIfUnused(Loaded? model)
    {
        lock (_gate)
        {
            if (model is not { Users: 0, IsReleased: false })
            {
                return;
            }

            model.IsReleased = true;
        }

        _ = Task.Run(() => model.Recognizer.DisposeAsync().AsTask());
    }

    private sealed class Loaded
    {
        public Loaded(SpeechModel model, ISpeechRecognizer recognizer, Func<Loaded, Task> warmUp)
        {
            (Model, Recognizer) = (model, recognizer);
            WarmUp = new(() => warmUp(this));
        }

        public SpeechModel Model { get; }

        public ISpeechRecognizer Recognizer { get; }

        public Lazy<Task> WarmUp { get; }

        /// <summary>How many calls are using it now.</summary>
        public int Users { get; set; }

        public bool IsReleased { get; set; }
    }
}
