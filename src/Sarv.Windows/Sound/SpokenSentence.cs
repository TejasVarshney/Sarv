using NAudio.Wave;
using Sarv.Core.Speaking;

namespace Sarv.Windows.Sound;

/// <param name="samples">Plain sound in this format.</param>
/// <param name="open">Opens the loudspeaker.</param>
internal sealed class SpokenSentence(byte[] samples, WaveFormat format, Func<Task<ISoundOutput>> open) : ISpokenSentence
{
    private const int Tries = 4;

    /// <summary>Windows needs a moment to choose another device when one is unplugged.</summary>
    private static readonly TimeSpan BetweenTries = TimeSpan.FromMilliseconds(250);

    /// <summary>A device that hangs must not stop the answer.</summary>
    private static readonly TimeSpan Late = TimeSpan.FromSeconds(3);

    /// <summary>Windows says it has finished up to 35 ms before the last sound was heard, and then cuts it off.</summary>
    private static readonly TimeSpan Tail = TimeSpan.FromMilliseconds(60);

    public TimeSpan Length { get; } = TimeSpan.FromSeconds((double)samples.Length / format.AverageBytesPerSecond);

    public Task PlayAsync(Action started, CancellationToken ct) => Task.Run(() => PlayToTheEndAsync(started, ct), ct);

    public void Dispose()
    {
        // The sound is only in memory.
    }

    private async Task PlayToTheEndAsync(Action started, CancellationToken ct)
    {
        var sound = new Sound(samples, format, started);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await PlayOnOneDeviceAsync(sound, ct).ConfigureAwait(false);
                return;
            }
            catch (Exception e) when (e is not (OperationCanceledException or TimeoutException) && attempt < Tries)
            {
                await Task.Delay(BetweenTries, ct).ConfigureAwait(false);
                sound.GoBack(WasapiOutput.Ahead);
            }
        }
    }

    private async Task PlayOnOneDeviceAsync(Sound sound, CancellationToken ct)
    {
        using var output = await OpenAsync(ct).ConfigureAwait(false);
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        output.Stopped += failure =>
        {
            if (failure is null)
            {
                ended.TrySetResult();
            }
            else
            {
                ended.TrySetException(failure);
            }
        };
        using var silence = ct.Register(() =>
        {
            output.Dispose();
            ended.TrySetCanceled(ct);
        });
        ct.ThrowIfCancellationRequested();
        output.Start(sound);
        await ended.Task.WaitAsync(Length + Late, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        sound.HasBegun();
    }

    /// <summary>A device that opens after the student wanted silence is closed again.</summary>
    private async Task<ISoundOutput> OpenAsync(CancellationToken ct)
    {
        var opening = Task.Run(open, CancellationToken.None);
        try
        {
            return await opening.WaitAsync(Late, ct).ConfigureAwait(false);
        }
        catch
        {
            _ = opening.ContinueWith(o => o.Result.Dispose(), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
            throw;
        }
    }

    /// <summary>What the device takes the sound from. The place in it stays when the device changes.</summary>
    private sealed class Sound(byte[] samples, WaveFormat format, Action started) : IWaveProvider
    {
        private readonly int _end = samples.Length + Bytes(format, Tail);
        private Action? _started = started;
        private int _position;

        public WaveFormat WaveFormat => format;

        /// <summary>The device first takes some sound ahead. When it asks again, the first of it is being heard.</summary>
        public int Read(Span<byte> buffer)
        {
            if (_position > 0)
            {
                HasBegun();
            }

            var length = Math.Min(buffer.Length, _end - _position);
            var spoken = Math.Clamp(samples.Length - _position, 0, length);
            samples.AsSpan(Math.Min(_position, samples.Length), spoken).CopyTo(buffer);
            buffer[spoken..length].Clear();
            _position += length;
            return length;
        }

        public void HasBegun() => Interlocked.Exchange(ref _started, null)?.Invoke();

        public void GoBack(TimeSpan by) => _position = Math.Max(0, _position - Bytes(format, by));

        private static int Bytes(WaveFormat format, TimeSpan length) =>
            (int)(length.TotalSeconds * format.SampleRate) * format.BlockAlign;
    }
}
