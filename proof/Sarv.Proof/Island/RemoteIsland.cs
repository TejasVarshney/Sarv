using System.Diagnostics;
using System.Globalization;
using Sarv.Core.Geometry;

namespace Sarv.Proof.Island;

/// <summary>The app, started as a program of its own that obeys lines. See Orders in Sarv.Shell.</summary>
internal class RemoteSarv : IDisposable
{
    private readonly Process _process;
    private readonly System.Text.StringBuilder _complaints = new();

    public RemoteSarv(params string[] words)
    {
        // What students get knows neither stand-ins nor windows that can be in a picture.
        var program = words is ["--folder", ..] ? Program : ProgramWithStandIns;
        Report.Info("program", $"{program}, built {File.GetLastWriteTime(program):HH:mm:ss}");
        _process = Process.Start(new ProcessStartInfo(program, words)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            StandardInputEncoding = new System.Text.UTF8Encoding(false), StandardOutputEncoding = System.Text.Encoding.UTF8,
        })!;
        _process.ErrorDataReceived += (_, e) => _complaints.AppendLine(e.Data);
        _process.BeginErrorReadLine();
    }

    /// <summary>The app as students get it.</summary>
    public static string Program { get; } = Built($"{Path.GetFileName(AppContext.BaseDirectory.TrimEnd('\\'))}_win-x64");

    /// <summary>The same with a demo and modes for pictures; see the folder Testing in Sarv.Shell.</summary>
    public static string ProgramWithStandIns { get; } = Built("standins");

    private static string Built(string how) => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "Sarv.Shell", how, "Sarv.exe"));

    /// <summary>What it wrote as errors.</summary>
    public string Complaints => _complaints.ToString().Trim();

    public Process Process => _process;

    public int ProcessId => _process.Id;

    public string Ask(string order)
    {
        _process.StandardInput.WriteLine(order);
        var answer = Answer();
        if (answer != "fault")
        {
            return answer;
        }

        Thread.Sleep(300);
        throw new InvalidOperationException($"The app could not do '{order}'. {_complaints}");
    }

    public void Tell(string order) => _process.StandardInput.WriteLine(order);

    protected string Answer()
    {
        var line = _process.StandardOutput.ReadLineAsync();
        if (line.Wait(20_000) && line.Result is { } text)
        {
            return text;
        }

        Thread.Sleep(300);
        throw new InvalidOperationException($"The app does not answer; it {(_process.HasExited ? $"ended with 0x{_process.ExitCode:X8}" : "still runs")}. {_complaints}");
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

/// <summary>The app with only its island, or with the demo.</summary>
internal sealed class RemoteIsland : RemoteSarv
{
    public RemoteIsland(params string[] more)
        : base(more is ["--demo", ..] ? more : ["--test-island", .. more]) => Handle = nint.Parse(Answer(), CultureInfo.InvariantCulture);

    public nint Handle { get; }

    /// <summary>The pill as it is now, in screen pixels, and the radius of its corners.</summary>
    public (RectD Place, double Corner) Where()
    {
        var n = Ask("where").Split(' ').Select(w => double.Parse(w, CultureInfo.InvariantCulture)).ToArray();
        return (new(n[0], n[1], n[2], n[3]), n[4]);
    }
}
