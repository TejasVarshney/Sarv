using System.Diagnostics;
using Sarv.Core.Listening;

namespace Sarv.Windows.Sound;

internal sealed class Recording : IRecording
{
    private const int Longest = 120 * Microphone.SamplesPerSecond;

    /// <summary>Longer than a microphone keeps sound back. A device that says nothing is not waited for any longer.</summary>
    private static readonly TimeSpan LongestTail = TimeSpan.FromMilliseconds(300);

    private readonly object _gate = new();
    private readonly List<float> _samples = new(30 * Microphone.SamplesPerSecond);
    private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ISoundSource _source;
    private readonly SoundLevel _level;
    private TimeSpan _until = TimeSpan.MaxValue;
    private Exception? _failure;
    private int _off;

    public Recording(ISoundSource source)
    {
        _source = source;
        _level = new SoundLevel(Microphone.SamplesPerSecond, loud => Level?.Invoke(loud));
        source.Heard += OnHeard;
        source.Ended += e =>
        {
            _failure = e;
            _ended.TrySetResult();
        };
    }

    public event Action<float>? Level;

    public async Task<float[]> StopAsync()
    {
        lock (_gate)
        {
            _until = Stopwatch.GetElapsedTime(0);
        }

        await Task.WhenAny(_ended.Task, Task.Delay(LongestTail)).ConfigureAwait(false);
        TurnOff();
        lock (_gate)
        {
            return _samples.Count == 0 && _failure is { } failure ? throw Microphone.Explain(failure) : [.. _samples];
        }
    }

    public ValueTask DisposeAsync()
    {
        TurnOff();
        lock (_gate)
        {
            _samples.Clear();
        }

        return default;
    }

    private void OnHeard(ReadOnlySpan<short> mono16k, TimeSpan heardUntil)
    {
        lock (_gate)
        {
            if (_ended.Task.IsCompleted)
            {
                return;
            }

            foreach (var sample in mono16k[..Math.Min(mono16k.Length, Longest - _samples.Count)])
            {
                _samples.Add(sample / 32768f);
            }

            if (_samples.Count == Longest)
            {
                _ended.TrySetResult();

                // Not here: the microphone's own thread cannot wait for itself to end.
                _ = Task.Run(TurnOff);
            }
            else if (heardUntil >= _until)
            {
                _ended.TrySetResult();
            }
        }

        _level.Hear(mono16k);
    }

    private void TurnOff()
    {
        if (Interlocked.Exchange(ref _off, 1) == 0)
        {
            _source.Dispose();
        }
    }
}
