using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Sarv.Core.Listening;

namespace Sarv.Windows.Sound;

/// <summary>Records from the PC's microphones. Nothing is ever written to the disk.</summary>
public sealed class Microphone : IMicrophone
{
    internal const int SamplesPerSecond = 16_000;

    // Windows' own numbers for what can go wrong.
    private const int NotFound = unchecked((int)0x80070490);
    private const int FileNotFound = unchecked((int)0x80070002);
    private const int AccessDenied = unchecked((int)0x80070005);
    private const int DeviceVanished = unchecked((int)0x88890004);
    private const int DeviceInUse = unchecked((int)0x8889000A);

    /// <summary>Long enough to hold the key until the app listens.</summary>
    private static readonly TimeSpan ReadyFor = TimeSpan.FromSeconds(2);

    private readonly object _gate = new();
    private readonly Func<string?, Task<ISoundSource>> _open;
    private readonly Func<string?, IDisposable> _hold;
    private readonly ITimer _letGo;
    private Task<IDisposable?>? _held;
    private string? _heldId;

    public Microphone()
        : this(WasapiSource.OpenAsync, WasapiSource.Hold, TimeProvider.System)
    {
    }

    internal Microphone(Func<string?, Task<ISoundSource>> open)
        : this(open, _ => throw new NotSupportedException(), TimeProvider.System)
    {
    }

    /// <param name="open">Opens the device with this id, or Windows' default for null.</param>
    /// <param name="hold">Makes Windows get this device ready without listening, until it is disposed.</param>
    internal Microphone(Func<string?, Task<ISoundSource>> open, Func<string?, IDisposable> hold, TimeProvider time)
    {
        (_open, _hold) = (open, hold);
        _letGo = time.CreateTimer(_ => LetGo(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>What speech recognition needs. Windows converts to it from whatever the microphone gives.</summary>
    internal static WaveFormat Format { get; } = new(SamplesPerSecond, 16, 1);

    public IReadOnlyList<MicrophoneInfo> List()
    {
        using var devices = new MMDeviceEnumerator();
        var found = new List<MicrophoneInfo>();
        foreach (var device in devices.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
        {
            using (device)
            {
                found.Add(new(device.ID, device.FriendlyName));
            }
        }

        return found;
    }

    /// <summary>
    /// Call it when the key goes down, so that <see cref="StartAsync"/> is quick: Windows needs about 200 ms to get a
    /// microphone ready. It does not wait and does not listen. Safe to call often.
    /// </summary>
    public void Prepare(string? deviceId)
    {
        lock (_gate)
        {
            if (_held is null || _heldId != deviceId)
            {
                LetGo();
                _heldId = deviceId;
                _held = Task.Run(() => TryHold(deviceId));
            }

            _letGo.Change(ReadyFor, Timeout.InfiniteTimeSpan);
        }
    }

    /// <remarks>A chosen microphone that is not connected now gives way to Windows' default.</remarks>
    public Task<IRecording> StartAsync(string? deviceId, CancellationToken ct) => Task.Run(() => OpenAsync(deviceId, ct), ct);

    internal static MicrophoneUnavailableException Explain(Exception e) => new(
        e.HResult switch
        {
            NotFound or FileNotFound or DeviceVanished => MicrophoneProblem.NoneConnected,
            AccessDenied => MicrophoneProblem.BlockedByWindows,
            DeviceInUse => MicrophoneProblem.InUse,
            _ => MicrophoneProblem.Unknown,
        },
        e);

    private static bool IsFromDevice(Exception e) =>
        e is COMException or InvalidOperationException or UnauthorizedAccessException or IOException or ArgumentException;

    private IDisposable? TryHold(string? deviceId)
    {
        try
        {
            return _hold(deviceId);
        }
        catch (Exception e) when (IsFromDevice(e))
        {
            // Starting will say what is wrong, if the student goes on.
            return null;
        }
    }

    private void LetGo()
    {
        lock (_gate)
        {
            _held?.ContinueWith(held => held.Result?.Dispose(), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
            _held = null;
        }
    }

    private async Task<IRecording> OpenAsync(string? deviceId, CancellationToken ct)
    {
        ISoundSource? source = null;
        try
        {
            source = await OpenOrDefaultAsync(deviceId).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            var recording = new Recording(source);
            source.Start();
            ct.ThrowIfCancellationRequested();
            return recording;
        }
        catch (OperationCanceledException)
        {
            source?.Dispose();
            throw;
        }
        catch (Exception e) when (IsFromDevice(e))
        {
            source?.Dispose();
            throw Explain(e);
        }
    }

    private async Task<ISoundSource> OpenOrDefaultAsync(string? deviceId)
    {
        if (deviceId is not null)
        {
            try
            {
                return await _open(deviceId).ConfigureAwait(false);
            }
            catch (Exception e) when (e.HResult is NotFound or FileNotFound or DeviceVanished)
            {
                // It is unplugged. The student still wants to be heard.
            }
        }

        return await _open(null).ConfigureAwait(false);
    }
}
