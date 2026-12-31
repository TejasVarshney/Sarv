namespace Sarv.Proof;

/// <summary>Prints one line per check and remembers whether they all passed.</summary>
internal sealed class Report
{
    public bool AllPassed { get; private set; } = true;

    public int ExitCode => AllPassed ? 0 : 1;

    public void Check(string name, bool passed, string measured)
    {
        AllPassed &= passed;
        Console.WriteLine($"{(passed ? "PASS" : "FAIL")}  {name,-19} {measured}");
    }

    public static void Info(string name, string text) => Console.WriteLine($"info  {name,-19} {text}");
}
