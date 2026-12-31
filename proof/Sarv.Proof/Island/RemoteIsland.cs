using System.Diagnostics;
using System.Globalization;
using Sarv.Core.Geometry;

namespace Sarv.Proof.Island;

/// <summary>The app's own island, started as a program of its own that obeys lines. See TestIsland in Sarv.Shell.</summary>
internal sealed class RemoteIsland : IDisposable
{
    private readonly Process _process;

    public RemoteIsland(params string[] more)
    {
        var program = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "Sarv.Shell", $"{Path.GetFileName(AppContext.BaseDirectory.TrimEnd('\\'))}_win-x64", "Sarv.exe"));
        Report.Info("program", $"{program}, built {File.GetLastWriteTime(program):HH:mm:ss}");
        var start = new ProcessStartInfo(program, ["--test-island", .. more])
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false,
            StandardInputEncoding = new System.Text.UTF8Encoding(false), StandardOutputEncoding = System.Text.Encoding.UTF8,
        };

        _process = Process.Start(start)!;
        Handle = nint.Parse(Answer());
    }

    public nint Handle { get; }

    public int ProcessId => _process.Id;

    /// <summary>The pill as it is now, in screen pixels, and the radius of its corners.</summary>
    public (RectD Place, double Corner) Where()
    {
        var n = Ask("where").Split(' ').Select(w => double.Parse(w, CultureInfo.InvariantCulture)).ToArray();
        return (new(n[0], n[1], n[2], n[3]), n[4]);
    }

    public string Ask(string order)
    {
        _process.StandardInput.WriteLine(order);
        return Answer();
    }

    private string Answer()
    {
        var line = _process.StandardOutput.ReadLineAsync();
        return line.Wait(20_000) && line.Result is { } text ? text : throw new InvalidOperationException("The island does not answer.");
    }

    public void Dispose()
    {
        _process.StandardInput.Close();
        if (!_process.WaitForExit(3000))
        {
            _process.Kill();
        }

        _process.Dispose();
    }
}
