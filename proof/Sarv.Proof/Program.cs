using Sarv.Proof;
using Windows.Win32;
using Windows.Win32.UI.HiDpi;

// This must come before anything asks Windows about positions, or Windows answers in scaled-down numbers.
PInvoke.SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
Console.OutputEncoding = System.Text.Encoding.UTF8;

switch (args)
{
    case ["overlay"]:
        return OverlayProof.Run();
    case ["overlay", "--watch", var seconds]:
        return OverlayProof.Watch(TimeSpan.FromSeconds(int.Parse(seconds)));
    case ["capture"]:
        return CaptureProof.Run();
    case ["capture", "--watch"]:
        return CaptureProof.Watch();
    case ["test-window", var picture]:
        return TestWindow.Run(Enum.Parse<TestPicture>(picture, ignoreCase: true));
    default:
        Console.WriteLine("""
            Usage: Sarv.Proof <command>
              overlay                    Check the see-through window by measurement (about 25 s)
              overlay --watch <seconds>  Keep drawing over whatever is on screen, for a person to judge
              capture                    Check that the screen can be read without the drawings (about 25 s)
              capture --watch            Take 20 pictures slowly, so a person can look for flicker
            """);
        return 2;
}
