using System.Diagnostics;
using Sarv.Core.Geometry;

namespace Sarv.Windows.Tests;

/// <summary>
/// Another program with a window that never answers. It has to be another one: Windows lets questions about the windows of
/// one program wait for each other, so a hanging window of the test itself would hold up the test's other windows.
/// </summary>
internal sealed class HangingProgram : IDisposable
{
    private readonly Process _program;

    public HangingProgram(RectD at)
    {
        // A visible, bordered window above the others that never takes the focus. Reading a line answers no messages.
        var script = $$"""
            Add-Type -AssemblyName System.Windows.Forms
            $wanted = New-Object System.Windows.Forms.CreateParams
            $wanted.ClassName = 'Static'
            $wanted.Style = -1870659584
            $wanted.ExStyle = 0x08000088
            $wanted.X = {{at.X}}; $wanted.Y = {{at.Y}}; $wanted.Width = {{at.Width}}; $wanted.Height = {{at.Height}}
            $window = New-Object System.Windows.Forms.NativeWindow
            $window.CreateHandle($wanted)
            [Console]::Out.WriteLine('open')
            [void][Console]::In.ReadLine()
            """;
        _program = Process.Start(new ProcessStartInfo("powershell.exe", ["-NoProfile", "-NonInteractive", "-Command", script])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        })!;
        Assert.Equal("open", _program.StandardOutput.ReadLine());
    }

    public void Dispose()
    {
        _program.StandardInput.Close();
        if (!_program.WaitForExit(3000))
        {
            _program.Kill();
        }

        _program.Dispose();
    }
}
