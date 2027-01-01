using Sarv.Proof;
using Sarv.Proof.Commands;
using Windows.Win32;
using Windows.Win32.UI.HiDpi;

// This must come before anything asks Windows about positions, or Windows answers in scaled-down numbers.
PInvoke.SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
Console.OutputEncoding = System.Text.Encoding.UTF8;

ProofCommand[] commands =
    [.. Stage0Commands.All, .. DrawingCommands.All, .. WindowsCommands.All, .. AiCommands.All, .. IslandCommands.All, .. BoardCommands.All];

if (commands.Where(c => c.Fits(args)).MaxBy(c => c.Words.Length) is not { } command
    || args.Length - command.Words.Length < command.Usage.Split(' ').Count(w => w.StartsWith('<')))
{
    Console.WriteLine("Usage: Sarv.Proof <command>");
    foreach (var c in commands)
    {
        Console.WriteLine($"  {$"{c.Name} {c.Usage}",-32} {c.Help}");
    }

    return 2;
}

using var turn = command.UsesScreen ? ScreenTurn.Take($"Sarv.Proof {command.Name}") : null;
return await command.Run(args[command.Words.Length..]);
