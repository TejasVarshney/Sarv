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
    case ["scroll", "--self-test"]:
        return ScrollProof.SelfTest();
    case ["scroll"]:
        return ScrollProof.Run(TimeSpan.FromSeconds(30));
    case ["draw"]:
        return DrawProof.OnScreen();
    case ["draw", "--file", var path, var seconds]:
        return DrawProof.ToFile(path, TimeSpan.FromSeconds(double.Parse(seconds, System.Globalization.CultureInfo.InvariantCulture)));
    case ["make-picture", var path]:
        PictureFile.Save(path, PlantCell.Width, PlantCell.Height, PlantCell.Draw);
        return 0;
    case ["speech", "--record"]:
        return await SpeechProof.Record(again: false);
    case ["speech", "--judge"]:
        return await SpeechProof.Record(again: true);
    case ["speech"]:
        return await SpeechProof.Compare();
    case ["ask", var model]:
        return await AskProof.Run(model, typed: false);
    case ["ask", var model, "--typed"]:
        return await AskProof.Run(model, typed: true);
    case ["circles", .. var models] when models.Length > 0:
        return await CircleProof.Run(models);
    case ["test-window", var picture]:
        return TestWindow.Run(Enum.Parse<TestPicture>(picture, ignoreCase: true));
    default:
        Console.WriteLine("""
            Usage: Sarv.Proof <command>
              overlay                    Check the see-through window by measurement (about 25 s)
              overlay --watch <seconds>  Keep drawing over whatever is on screen, for a person to judge
              capture                    Check that the screen can be read without the drawings (about 25 s)
              capture --watch            Take 20 pictures slowly, so a person can look for flicker
              scroll --self-test         Follow a test page that scrolls itself, with known positions (about 30 s)
              scroll                     Follow the spot under the pointer for 30 s while a person scrolls
              draw                       Draw one of each screen command, until a person clicks Clear (2 minutes at most)
              draw --file <png> <s>      The same drawing after <s> seconds, into a picture file
              make-picture <png>         Draw the plant cell used by the ask proof
              speech --record            Record five questions, and ask the person whether they were heard right
              speech --judge             Ask the same about the recordings that exist
              speech                     Read every recording with both speech models, timed
              ask <model>                Ask Claude Code the recorded questions about the plant cell, timed
              ask <model> --typed        The same with typed questions, without speech recognition
              circles <model>...         How exactly each AI circles the parts, for two picture sizes; the screen is not used
            """);
        return 2;
}
