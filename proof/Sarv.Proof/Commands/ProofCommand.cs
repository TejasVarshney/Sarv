namespace Sarv.Proof.Commands;

/// <param name="Name">What to type. It can include an option, such as "draw --file"; the longest name that fits wins.</param>
/// <param name="Usage">What follows the name, for the list of commands.</param>
/// <param name="UsesScreen">Whether it shows a window, reads the screen or uses sound. It then waits for its turn.</param>
/// <param name="Run">Gets what was typed after the name, and gives the exit code.</param>
internal sealed record ProofCommand(string Name, string Usage, string Help, bool UsesScreen, Func<string[], Task<int>> Run)
{
    public bool Fits(string[] typed) => typed.Take(Words.Length).SequenceEqual(Words);

    public string[] Words => Name.Split(' ');

    /// <summary>For commands that take no time to wait for anything.</summary>
    public static Func<string[], Task<int>> Now(Func<string[], int> run) => typed => Task.FromResult(run(typed));
}
