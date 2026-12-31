using System.Security.Cryptography;
using System.Text;
using Windows.Win32;

namespace Sarv.Shell;

/// <summary>Sees to it that Sarv runs once for each folder of settings. A later copy asks the first to open the island.</summary>
internal sealed class SingleCopy : IDisposable
{
    private readonly EventWaitHandle _open;
    private readonly RegisteredWaitHandle _waiting;

    private SingleCopy(EventWaitHandle open, Action opened) =>
        (_open, _waiting) = (open, ThreadPool.RegisterWaitForSingleObject(open, (_, _) => opened(), null, Timeout.Infinite, executeOnlyOnce: false));

    /// <param name="opened">A later copy was started. Comes on another thread.</param>
    /// <returns>Null when Sarv runs already. It has been asked to open then.</returns>
    public static SingleCopy? Take(string privateFolder, Action opened)
    {
        // Two students of one PC have two folders, and a name may not contain one.
        var folder = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(privateFolder).ToUpperInvariant())))[..16];
        var open = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\Sarv.Open.{folder}", out var isFirst);
        if (isFirst)
        {
            return new(open, opened);
        }

        // The student has just started this copy, so it may hand the front to the first one.
        PInvoke.AllowSetForegroundWindow(uint.MaxValue);
        open.Set();
        open.Dispose();
        return null;
    }

    public void Dispose()
    {
        _waiting.Unregister(null);
        _open.Dispose();
    }
}
