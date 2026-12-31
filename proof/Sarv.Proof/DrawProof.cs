using System.Diagnostics;
using System.Numerics;
using Sarv.Core.Geometry;
using Sarv.Core.Scenes;
using Sarv.Core.Script;
using Sarv.Ink;
using Sarv.Overlay;
using Sarv.Windows;
using Vortice.Direct2D1;

namespace Sarv.Proof;

/// <summary>Draws one of each screen command, on the overlay for a person or into a picture file.</summary>
internal static class DrawProof
{
    private const int Width = 1400;
    private const int Height = 800;
    private static readonly TimeSpan Longest = TimeSpan.FromMinutes(2);

    private static readonly ScriptCommand[] Commands =
    [
        new Circle(new(230, 260), 130, 100, "Nucleus", null),
        new Circle(new(560, 260), 110, 90, "केंद्रक", null),
        new Box(new(760, 170, 220, 170), false, "Box", null),
        new Box(new(1060, 180, 250, 60), true, "Highlight", null),
        new Underline(new(1060, 330), new(1310, 330), null),
        new Polyline(PolylineKind.Arrow, [new(120, 620), new(360, 500)], false, null),
        new Polyline(PolylineKind.Arrow, [new(420, 640), new(520, 500), new(660, 620)], false, null),
        new Polyline(PolylineKind.Line, [new(720, 620), new(900, 500)], false, null),
        new Polyline(PolylineKind.Path, [new(980, 640), new(1060, 500), new(1140, 640)], true, null),
        new WrittenText("F = ma,  क्षेत्र  हिन्दी  प्रकाश संश्लेषण", new(120, 690)),
        new PointedLabel("Cell wall", new(1180, 480), new(1100, 570)),
    ];

    public static int OnScreen()
    {
        for (var left = 5; left > 0; left--)
        {
            Console.WriteLine($"Drawing starts in {left} s");
            Thread.Sleep(1000);
        }

        var monitor = Monitors.AtPointer();
        var scene = MakeScene();
        using var overlay = new OverlayWindow(monitor);
        InkRenderer? ink = null;
        ID2D1DeviceContext? madeFor = null;
        using var button = new ClearButton(monitor);
        using var clicked = new ManualResetEventSlim();
        button.Clicked += clicked.Set;
        scene.Changed += () => (scene.Items.Count > 0 ? (Action)button.Show : button.Hide)();
        overlay.Show();
        button.Show();
        var clock = Stopwatch.StartNew();
        while (scene.Items.Count > 0 && clock.Elapsed < Longest)
        {
            if (clicked.IsSet)
            {
                scene.Clear();
            }

            overlay.Render(context =>
            {
                if (madeFor != context)
                {
                    ink?.Dispose();
                    (ink, madeFor) = (new InkRenderer(context), context);
                }

                context.Transform = Matrix3x2.CreateTranslation((float)(monitor.Bounds.Width - Width) / 2, (float)(monitor.Bounds.Height - Height) / 2);
                Draw(ink!, scene, clock.Elapsed);
                context.Transform = Matrix3x2.Identity;
            });
        }

        ink?.Dispose();
        if (scene.Items.Count == 0)
        {
            Console.WriteLine("Cleared by the button");
            Thread.Sleep(2000); // the overlay is still there, so anything left behind would be seen
        }

        Console.WriteLine("Finished");
        return 0;
    }

    /// <summary>The drawing at one moment, on a plain light background.</summary>
    public static int ToFile(string path, TimeSpan at)
    {
        PictureFile.Save(path, Width, Height, context =>
        {
            using var ink = new InkRenderer(context);
            Draw(ink, MakeScene(), at);
        });
        return 0;
    }

    private static Scene MakeScene()
    {
        var scene = new Scene();
        var answer = Guid.NewGuid();
        foreach (var command in Commands)
        {
            scene.Add(answer, command, null);
        }

        return scene;
    }

    /// <summary>Each item starts when the one before it is finished.</summary>
    private static void Draw(InkRenderer ink, Scene scene, TimeSpan at)
    {
        foreach (var item in scene.Items)
        {
            if (at <= TimeSpan.Zero)
            {
                return;
            }

            ink.Draw(item, at, 1);
            at -= ink.Duration(item);
        }
    }
}
