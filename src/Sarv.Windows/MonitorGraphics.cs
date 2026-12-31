using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Sarv.Windows;

/// <summary>
/// Opens the graphics card that a monitor is plugged into. Laptops often have two cards, and drawing or
/// capturing on the wrong one is slow or fails.
/// </summary>
public static class MonitorGraphics
{
    public static ID3D11Device CreateDevice(string monitorDeviceName, out IDXGIOutput1 output)
    {
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        for (uint a = 0; factory.EnumAdapters1(a, out var adapter).Success; a++)
        {
            using (adapter)
            {
                for (uint o = 0; adapter.EnumOutputs(o, out var candidate).Success; o++)
                {
                    using (candidate)
                    {
                        if (candidate.Description.DeviceName != monitorDeviceName)
                        {
                            continue;
                        }

                        D3D11.D3D11CreateDevice(adapter, DriverType.Unknown, DeviceCreationFlags.BgraSupport, null!, out var device).CheckError();
                        output = candidate.QueryInterface<IDXGIOutput1>();
                        return device!;
                    }
                }
            }
        }

        throw new InvalidOperationException($"No graphics card drives the monitor {monitorDeviceName}.");
    }
}
