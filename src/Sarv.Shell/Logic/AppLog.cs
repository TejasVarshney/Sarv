using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Sarv.Core.Teaching;

namespace Sarv.Shell.Logic;

internal enum LogNote
{
    Started,

    /// <summary>The island is on the screen, and the key works.</summary>
    Ready,
    AskedToOpenByAnotherCopy,
    SettingsAreHeld,
    Paused,
    GoesOn,

    /// <summary>It opens quickly from now on.</summary>
    BoardIsReady,

    /// <summary>With the list of boards, from the island.</summary>
    BoardsOpened,
    BoardClosed,
    Quit,
}

/// <summary>
/// A file with times and failures, to find out why something went wrong or took long. No question, answer, picture or
/// key can get into it: it takes no free text from anywhere. Of a fault it keeps the kind and where it happened, never
/// its message, because messages can repeat what the student asked. As a trace listener it gets what the core reports.
/// </summary>
internal sealed partial class AppLog(string path, TimeProvider time) : TraceListener
{
    private const int Largest = 1 << 20;

    private readonly Lock _gate = new();
    private TeacherState? _state;
    private long _since;

    public override bool IsThreadSafe => true;

    public void Note(LogNote note) => Add(note.ToString());

    public void Follow(TeacherView view)
    {
        string line;
        lock (_gate)
        {
            if (view.State == _state && view.State != TeacherState.Problem)
            {
                return;
            }

            var took = _state is null or TeacherState.Idle ? "" : FormattableString.Invariant($", after {time.GetElapsedTime(_since).TotalSeconds:F1} s");
            line = view.State + (view.Problem is { } problem ? $" {problem}" : "") + took;
            (_state, _since) = (view.State, time.GetTimestamp());
        }

        Add(line);
    }

    /// <summary>Tells a microphone that gave nothing from speech that was not understood. The sound itself is kept nowhere.</summary>
    public void Recorded(TimeSpan length, float loudest) => Add(FormattableString.Invariant($"Recorded {length.TotalSeconds:F1} s, loudest {loudest:F4}"));

    public void BoardOpened(BoardWish by, TimeSpan took) => Add(FormattableString.Invariant($"Board opened {by}, after {took.TotalSeconds:F2} s"));

    public void Fault(Exception fault) => Add("Fault" + Describe(fault));

    public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? message)
    {
        if (string.IsNullOrEmpty(message))
        {
            return;
        }

        // The core writes "What failed: the fault". Its own words are fixed; the fault's may repeat the question.
        var parts = message.Split(": ", 2);
        Add(parts.Length == 1 ? parts[0] : $"{parts[0]}:{Kinds(parts[1])}{Places(parts[1])}");
    }

    public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? format, params object?[]? args) =>
        TraceEvent(eventCache, source, eventType, id, format);

    /// <summary>Anybody can write anything here, so it is not taken.</summary>
    public override void Write(string? message)
    {
    }

    public override void WriteLine(string? message)
    {
    }

    private static string Describe(Exception fault)
    {
        var kinds = "";
        for (var e = fault; e is not null; e = e.InnerException)
        {
            kinds += FormattableString.Invariant($" {e.GetType().FullName} 0x{e.HResult:X8}");
        }

        return kinds + Places(fault.StackTrace ?? "");
    }

    private static string Kinds(string fault) => string.Concat(KindOfFault().Matches(fault).Select(m => " " + m.Value));

    /// <summary>The methods, without the folders the program was built in.</summary>
    private static string Places(string stack) =>
        string.Concat(PlaceOfFault().Matches(stack).Take(12).Select(m => $"{Environment.NewLine}    {m.Groups[1].Value}"));

    // Only names that begin a fault, and only of programs' own kinds.
    [GeneratedRegex(@"(?:^|(?<=---> ))(?:System|Sarv|Microsoft|Windows)\.[\w.+]*Exception(?=[ :(\r\n]|$)")]
    private static partial Regex KindOfFault();

    [GeneratedRegex(@"^   at ((?:System|Sarv|Microsoft|Windows|WinRT)\.[\w.+<>`\[\], |]+)\(", RegexOptions.Multiline)]
    private static partial Regex PlaceOfFault();

    private void Add(string line)
    {
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length > Largest - 4096)
                {
                    KeepNewest();
                }

                File.AppendAllText(path, $"{time.GetLocalNow().ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)} {line}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The log is there for the app, not the other way round.
            }
        }
    }

    private void KeepNewest()
    {
        var all = File.ReadAllBytes(path);
        var from = Array.IndexOf(all, (byte)'\n', all.Length - (Largest / 2)) + 1;
        File.WriteAllBytes(path, all[from..]);
    }
}
