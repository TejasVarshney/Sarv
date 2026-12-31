using Microsoft.Win32;

namespace Sarv.Windows;

/// <summary>Whether Sarv starts when this user signs in to Windows. Change it only when the student asked for that.</summary>
public static class StartWithWindows
{
    private const string Name = "Sarv";

    private static readonly IStartList Real = new RunKey();

    /// <summary>The programs that start with Windows. Setting null removes one.</summary>
    internal interface IStartList
    {
        string? this[string name] { get; set; }
    }

    public static bool IsOn => IsOnIn(Real, Program);

    private static string Program => Environment.ProcessPath ?? throw new InvalidOperationException("Windows does not say where Sarv is.");

    public static void Set(bool on) => Set(on, Real, Program);

    internal static bool IsOnIn(IStartList list, string program) => string.Equals(list[Name], Quoted(program), StringComparison.OrdinalIgnoreCase);

    internal static void Set(bool on, IStartList list, string program) => list[Name] = on ? Quoted(program) : null;

    /// <summary>Without quotes, Windows would try to run C:\Program first.</summary>
    private static string Quoted(string program) => $"\"{program}\"";

    private sealed class RunKey : IStartList
    {
        private const string Path = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public string? this[string name]
        {
            get
            {
                using var key = Registry.CurrentUser.OpenSubKey(Path);
                return key?.GetValue(name) as string;
            }
            set
            {
                using var key = Registry.CurrentUser.CreateSubKey(Path);
                if (value is null)
                {
                    key.DeleteValue(name, throwOnMissingValue: false);
                }
                else
                {
                    key.SetValue(name, value);
                }
            }
        }
    }
}
