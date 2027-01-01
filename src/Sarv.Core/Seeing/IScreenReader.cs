using Sarv.Core.Ai;
using Sarv.Core.Geometry;
using Sarv.Core.Tracking;

namespace Sarv.Core.Seeing;

/// <summary>What the student saw when they asked. It is held in memory only.</summary>
/// <param name="Image">What the AI gets, with password fields blacked out.</param>
/// <param name="Grey">The same moment in full size, for finding out whether the page moved since.</param>
/// <param name="Windows">Where every window was at that moment, topmost first, as from <see cref="IWindowTracker.All"/>.</param>
/// <param name="FullPng">The full-size picture for Save. It is made in the background, so that asking never waits for it.</param>
public sealed record ScreenPicture(
    AiImage Image, PixelMap Map, MonitorInfo Monitor, GrayFrame Grey, IReadOnlyList<WindowPlace> Windows, Task<byte[]> FullPng);

public interface IScreenReader : IDisposable
{
    /// <summary>Called when the key goes down, so that the picture is quick later. It does not wait. Safe to call often.</summary>
    void Prepare();

    /// <summary>The monitor under the pointer. It is known also when no picture can be taken.</summary>
    /// <exception cref="ScreenUnavailableException">Windows does not say where the pointer is.</exception>
    MonitorInfo PointedAt();

    /// <summary>The monitor under the pointer, without anything Sarv shows.</summary>
    /// <exception cref="ScreenUnavailableException">The screen cannot be read now. A later call may work.</exception>
    Task<ScreenPicture> TakeAsync(CancellationToken ct);

    /// <inheritdoc cref="TakeAsync(CancellationToken)"/>
    Task<ScreenPicture> TakeAsync(MonitorInfo monitor, CancellationToken ct);
}

public sealed class ScreenUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
