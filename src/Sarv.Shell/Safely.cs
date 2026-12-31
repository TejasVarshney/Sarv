using System.Diagnostics;
using Microsoft.UI.Dispatching;

namespace Sarv.Shell;

/// <summary>
/// WinUI ends the whole program when something that was queued to its thread, or a timer, meets a fault, without
/// asking App.UnhandledException. One fault should not take the island away from the student, so it is written down
/// and the rest goes on.
/// </summary>
internal static class Safely
{
    public static void Queue(this DispatcherQueue thread, Action action) => thread.TryEnqueue(() => Do(action));

    public static void Do(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceError($"The app met a fault: {e}");
        }
    }
}
