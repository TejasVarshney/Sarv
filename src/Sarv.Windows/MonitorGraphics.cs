using System.Runtime.CompilerServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Win32;
using Windows.Win32.Devices.Display;
using Windows.Win32.Foundation;

namespace Sarv.Windows;

/// <summary>Opens the graphics card that drives a monitor. Laptops often have two.</summary>
public static class MonitorGraphics
{
    public static ID3D11Device CreateDevice(string monitorDeviceName)
    {
        using var adapter = FindAdapter(monitorDeviceName);
        D3D11.D3D11CreateDevice(adapter, DriverType.Unknown, DeviceCreationFlags.BgraSupport, null!, out var device).CheckError();
        return device!;
    }

    /// <summary>The name of the card, for reports.</summary>
    public static string AdapterName(string monitorDeviceName)
    {
        using var adapter = FindAdapter(monitorDeviceName);
        return adapter.Description1.Description.TrimEnd('\0');
    }

    private static IDXGIAdapter1 FindAdapter(string monitorDeviceName)
    {
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        var driving = DrivingAdapter(monitorDeviceName);
        IDXGIAdapter1? owner = null;
        for (uint a = 0; factory.EnumAdapters1(a, out var adapter).Success; a++)
        {
            var id = adapter.Description1.Luid;
            if (driving is { } wanted && id.LowPart == wanted.LowPart && id.HighPart == wanted.HighPart)
            {
                owner?.Dispose();
                return adapter;
            }

            if (owner is null && Lists(adapter, monitorDeviceName))
            {
                owner = adapter;
            }
            else
            {
                adapter.Dispose();
            }
        }

        return owner ?? throw new InvalidOperationException($"No graphics card drives the monitor {monitorDeviceName}.");
    }

    private static bool Lists(IDXGIAdapter1 adapter, string monitorDeviceName)
    {
        for (uint o = 0; adapter.EnumOutputs(o, out var output).Success; o++)
        {
            using (output)
            {
                if (output.Description.DeviceName == monitorDeviceName)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Asks the display settings rather than DXGI: when the driver is told to prefer one card for every app,
    /// DXGI says that card has the screen even though the other one drives it.
    /// </summary>
    private static unsafe LUID? DrivingAdapter(string monitorDeviceName)
    {
        const QUERY_DISPLAY_CONFIG_FLAGS active = QUERY_DISPLAY_CONFIG_FLAGS.QDC_ONLY_ACTIVE_PATHS;
        if (PInvoke.GetDisplayConfigBufferSizes(active, out var pathCount, out var modeCount) != WIN32_ERROR.ERROR_SUCCESS)
        {
            return null;
        }

        var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
        var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
        fixed (DISPLAYCONFIG_PATH_INFO* path = paths)
        fixed (DISPLAYCONFIG_MODE_INFO* mode = modes)
        {
            if (PInvoke.QueryDisplayConfig(active, &pathCount, path, &modeCount, mode, null) != WIN32_ERROR.ERROR_SUCCESS)
            {
                return null;
            }
        }

        foreach (var path in paths.AsSpan(0, (int)pathCount))
        {
            var name = new DISPLAYCONFIG_SOURCE_DEVICE_NAME();
            name.header.type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME;
            name.header.size = (uint)Unsafe.SizeOf<DISPLAYCONFIG_SOURCE_DEVICE_NAME>();
            name.header.adapterId = path.sourceInfo.adapterId;
            name.header.id = path.sourceInfo.id;
            if (PInvoke.DisplayConfigGetDeviceInfo((DISPLAYCONFIG_DEVICE_INFO_HEADER*)&name) == 0
                && name.viewGdiDeviceName.ToString() == monitorDeviceName)
            {
                return path.sourceInfo.adapterId;
            }
        }

        return null;
    }
}
