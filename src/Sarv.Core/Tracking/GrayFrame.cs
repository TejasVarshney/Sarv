namespace Sarv.Core.Tracking;

/// <param name="Pixels">One byte of brightness per pixel, top row first, with no gap between rows.</param>
/// <param name="Ignore">Marks pixels covered by our own drawings, which say nothing about the page.</param>
public sealed record GrayFrame(byte[] Pixels, int Width, int Height, bool[]? Ignore = null);
