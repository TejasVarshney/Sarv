using Sarv.Shell.Island;
using Sarv.Shell.Testing;
using Sarv.Windows;

namespace Sarv.Shell;

public partial class App
{
    partial void StartTest(string[] words, ref bool isTest)
    {
        // The only way to windows of Sarv that can be in a picture.
        OutOfPictures.IsOff = words.Contains("--visible-to-capture");
        OutOfPictures.WatchThisThread();
        isTest = true;
        switch (words)
        {
            case ["--test-island", ..]:
                _running.Add(new TestIsland(new(Monitors.All().Single(m => m.IsPrimary))));
                break;
            case ["--test-board", ..]:
                _running.Add(new TestBoard(words.Contains("--apart"), words.SkipWhile(w => w != "--folder").ElementAtOrDefault(1)));
                break;
            case ["--test-whole", var folder, var png, .. var model]:
                _running.Add(new TestWhole(folder, png == "-" ? null : png, model.FirstOrDefault()));
                break;
            case ["--test-windows", ..]:
                _running.Add(new TestWindows());
                break;
            default:
                _running.Add(new Demo(words.Contains("--obey")));
                break;
        }
    }
}
