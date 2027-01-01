using Vortice.Direct3D11;

namespace Sarv.Windows;

/// <summary>Says when the graphics card was reset, also while nothing is drawn. It tells on a thread of its own.</summary>
public sealed class ResetWatch : IDisposable
{
    private readonly AutoResetEvent _reset = new(false);
    private readonly ID3D11Device4 _device;
    private readonly int _registration;
    private readonly RegisteredWaitHandle _waiting;

    public ResetWatch(ID3D11Device device, Action tell)
    {
        _device = device.QueryInterface<ID3D11Device4>();
        _registration = _device.RegisterDeviceRemovedEvent(_reset);
        _waiting = ThreadPool.RegisterWaitForSingleObject(_reset, (_, _) => tell(), null, Timeout.Infinite, executeOnlyOnce: true);
    }

    public void Dispose()
    {
        _device.UnregisterDeviceRemoved(_registration);
        _waiting.Unregister(null);
        _device.Dispose();
        _reset.Dispose();
    }
}
