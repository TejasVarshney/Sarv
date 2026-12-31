using System.Text;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Sarv.Shell;

/// <summary>How the proof app leads this program: one order per line on standard input, one line back for each.</summary>
internal static class Orders
{
    /// <summary>Ends the program when the input ends, so that no window stays behind when a check is broken off.</summary>
    public static void Obey(DispatcherQueue thread, Func<string, string> obey)
    {
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
        new Thread(() => Read(thread, obey)) { IsBackground = true }.Start();
    }

    private static void Read(DispatcherQueue thread, Func<string, string> obey)
    {
        using var orders = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
        while (orders.ReadLine() is { } line)
        {
            thread.TryEnqueue(() =>
            {
                var answer = "fault";
                Safely.Do(() => answer = obey(line));
                Console.WriteLine(answer);
            });
        }

        thread.TryEnqueue(Application.Current.Exit);

        // Whoever gave the orders may have been stopped by force, and then nobody else would end a program that hangs.
        Thread.Sleep(TimeSpan.FromSeconds(2));
        Environment.Exit(1);
    }
}
