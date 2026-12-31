using Sarv.AI.Programs;

namespace Sarv.AI.Tests;

public sealed class ProgramFinderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("sarv-test").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Nothing_installed_gives_nothing() => Assert.Null(Find());

    [Fact]
    public void A_program_on_PATH_is_found()
    {
        var exe = File("tools/claude.exe");
        Assert.Equal((exe, 0), Found(Find("empty", "tools")));
    }

    [Fact]
    public void The_installers_own_folder_is_looked_in_when_PATH_does_not_have_it()
    {
        var exe = File("home/.local/bin/claude.exe");
        Assert.Equal((exe, 0), Found(Find("empty")));
    }

    [Fact]
    public void A_program_on_PATH_comes_before_the_other_places()
    {
        File("home/.local/bin/claude.exe");
        Shim("npm", "claude", @"""%_prog%""  ""%dp0%\node_modules\claude\cli.js"" %*");
        File("npm/node_modules/claude/cli.js");
        File("npm/node.exe");
        var exe = File("tools/claude.exe");
        Assert.Equal((exe, 0), Found(Find("npm", "tools")));
    }

    /// <summary>What npm writes, word for word.</summary>
    [Fact]
    public void A_cmd_file_starts_node_with_its_script()
    {
        Shim("npm", "claude", @"endLocal & goto #_undefined_# 2>NUL || title %COMSPEC% & ""%_prog%""  ""%dp0%\node_modules\@anthropic-ai\claude-code\cli.js"" %*");
        var script = File("npm/node_modules/@anthropic-ai/claude-code/cli.js");
        var node = File("nodejs/node.exe");
        var found = Find("npm", "nodejs")!;
        Assert.Equal(node, found.File);
        Assert.Equal([script], found.FirstArguments);
    }

    [Fact]
    public void The_node_beside_the_cmd_file_is_preferred()
    {
        Shim("npm", "claude", @"""%_prog%""  ""%dp0%\cli.js"" %*");
        File("npm/cli.js");
        File("nodejs/node.exe");
        var node = File("npm/node.exe");
        Assert.Equal((node, 1), Found(Find("nodejs", "npm")));
    }

    /// <summary>npm writes this for packages that bring their own program.</summary>
    [Fact]
    public void A_cmd_file_that_starts_a_program_gives_that_program()
    {
        Shim("npm", "claude", @"""%dp0%\node_modules\claude\bin\claude.exe""   %*");
        var exe = File("npm/node_modules/claude/bin/claude.exe");
        Assert.Equal((exe, 0), Found(Find("npm")));
    }

    [Theory]
    [InlineData(@"powershell -File ""%dp0%\claude.ps1"" %*")]
    [InlineData(@"""%NODE_EXE%"" ""%CLI_JS%"" %*")]
    [InlineData(@"""%_prog%"" ""%dp0%\cli.js"" --unsafe %*")]
    [InlineData(@"""%_prog%"" --unsafe ""%dp0%\cli.js"" %*")]
    [InlineData(@"""%_prog%"" ""%dp0%\missing.js"" %*")]
    [InlineData("")]
    public void A_cmd_file_of_unknown_form_counts_as_not_installed(string lastLine)
    {
        Shim("npm", "claude", lastLine);
        File("npm/cli.js");
        File("npm/claude.ps1");
        File("npm/node.exe");
        Assert.Null(Find("npm"));
    }

    [Fact]
    public void A_cmd_file_without_node_counts_as_not_installed()
    {
        Shim("npm", "claude", @"""%_prog%""  ""%dp0%\cli.js"" %*");
        File("npm/cli.js");
        Assert.Null(Find("npm"));
    }

    /// <summary>A relative folder would mean whatever folder the app happens to be in.</summary>
    [Fact]
    public void Only_full_paths_on_PATH_are_used()
    {
        File("tools/claude.exe");
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, Path.Combine(_root, "tools"));
        Assert.SkipWhen(Path.IsPathFullyQualified(relative), "The temporary folder is on another drive.");
        Assert.Null(ProgramFinder.Find("claude", $"{relative};.;\\tools", Path.Combine(_root, "home")));
    }

    [Fact]
    public void Odd_entries_on_PATH_do_no_harm()
    {
        var exe = File("tools/claude.exe");
        var path = $";;\"{Path.Combine(_root, "tools")}\";C:\\a<b>|c";
        Assert.Equal((exe, 0), Found(ProgramFinder.Find("claude", "C:\\a<b>|c;" + path, Path.Combine(_root, "home"))));
    }

    private static (string, int) Found(ProgramStart? start) => (start!.File, start.FirstArguments.Count);

    private ProgramStart? Find(params string[] folders) =>
        ProgramFinder.Find("claude", string.Join(';', folders.Select(f => Path.Combine(_root, f))), Path.Combine(_root, "home"));

    private string File(string relative, string content = "")
    {
        var path = Path.GetFullPath(Path.Combine(_root, relative));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    private void Shim(string folder, string name, string lastLine) => File($"{folder}/{name}.cmd", $"""
        @ECHO off
        GOTO start
        :find_dp0
        SET dp0=%~dp0
        EXIT /b
        :start
        SETLOCAL
        CALL :find_dp0

        IF EXIST "%dp0%\node.exe" (
          SET "_prog=%dp0%\node.exe"
        ) ELSE (
          SET "_prog=node"
          SET PATHEXT=%PATHEXT:;.JS;=;%
        )

        {lastLine}

        """);
}
