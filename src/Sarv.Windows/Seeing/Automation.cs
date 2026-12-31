using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Sarv.Core.Geometry;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;

namespace Sarv.Windows.Seeing;

/// <summary>
/// Asks other programs about what is in their windows, through UI Automation. They answer when they like, or never, and
/// a question cannot be taken back. So it asks one thing at a time, away from the caller, and has no answer meanwhile.
/// </summary>
internal sealed class Automation
{
    // Windows' own limits are 2 and 20 seconds. A program that hangs would block the next questions for that long.
    private const uint ConnectionMilliseconds = 500;
    private const uint AnswerMilliseconds = 1000;

    private readonly Lazy<IUIAutomation2> _windows = new(() =>
    {
        var automation = (IUIAutomation2)new CUIAutomation8();
        automation.ConnectionTimeout = ConnectionMilliseconds;
        automation.TransactionTimeout = AnswerMilliseconds;
        return automation;
    });

    private int _busy;

    /// <summary>The answer, or <paramref name="otherwise"/> when it failed, took too long, or another question is still open.</summary>
    /// <param name="ask">Goes on after the limit. What it finds until then can be passed on by other ways.</param>
    [SuppressMessage("Design", "CA1031", Justification = "Any failure of the other program means the same: no answer.")]
    public async Task<T> AskAsync<T>(Func<IUIAutomation2, T> ask, T otherwise, TimeSpan limit, CancellationToken ct)
    {
        if (Interlocked.Exchange(ref _busy, 1) != 0)
        {
            return otherwise;
        }

        var asking = Task.Run(() =>
        {
            try
            {
                return Monitors.InPhysicalPixels(() => ask(_windows.Value));
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Log(e);
                return otherwise;
            }
            finally
            {
                Volatile.Write(ref _busy, 0);
            }
        }, CancellationToken.None);
        try
        {
            return await asking.WaitAsync(limit, ct).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return otherwise;
        }
    }

    public static void Log(Exception e) => Trace.TraceInformation($"Another program did not say what is in its window: {e.Message}");

    public static RectD ToRect(RECT r) => new(r.left, r.top, r.right - r.left, r.bottom - r.top);
}
