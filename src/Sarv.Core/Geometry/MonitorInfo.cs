namespace Sarv.Core.Geometry;

/// <param name="DeviceName">Windows' name for the monitor, such as \\.\DISPLAY1.</param>
/// <param name="Bounds">Physical pixels on the virtual desktop. Monitors left of or above the primary one have negative positions.</param>
/// <param name="Scale">Windows display scaling; 1.25 means 125%.</param>
public sealed record MonitorInfo(string DeviceName, RectD Bounds, double Scale, bool IsPrimary);
