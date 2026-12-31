using Sarv.Core.Geometry;
using BuiltIn = Sarv.AI.Tutoring.TestPicture;

namespace Sarv.Proof.Pictures;

/// <summary>Draws the picture that is built into the app for testing an AI, at the places the app expects.</summary>
internal static class HousePicture
{
    public static void Save(string path) => PictureFile.Save(path, BuiltIn.Width, BuiltIn.Height, context =>
    {
        using var canvas = new Canvas(context);
        canvas.Box(0, 0, 1000, 540, "CFE8F7");
        canvas.Box(0, 520, 1000, 120, "8DBF6A");
        canvas.Box(280, 270, 340, 270, "F3DDB8", "7A5A35", 4);
        canvas.Shape("B5523B", "7A3324", 4, (250, 275), (450, 130), (650, 275));

        Oval(canvas, Place("sun"), "F9C932", "D79A12");
        Box(canvas, Place("window"), "BFE3F5", "4A5F6B");
        canvas.Line("4A5F6B", 4, (525, 320), (525, 410));
        canvas.Line("4A5F6B", 4, (470, 365), (580, 365));
        Box(canvas, Place("door"), "7B4A2B", "4C2C18");
        canvas.Oval(394, 450, 6, 6, "F9C932");
        var tree = Place("tree");
        canvas.Box(tree.X + 68, tree.Y + 170, 34, tree.Height - 170, "7B4A2B");
        canvas.Oval(tree.X + 85, tree.Y + 105, 85, 105, "3F8F3F", "2B662B", 4);
    });

    private static RectD Place(string name) => BuiltIn.Parts.Single(p => p.Name == name).Place;

    private static void Oval(Canvas canvas, RectD r, string fill, string edge) =>
        canvas.Oval(r.X + (r.Width / 2), r.Y + (r.Height / 2), r.Width / 2, r.Height / 2, fill, edge, 4);

    private static void Box(Canvas canvas, RectD r, string fill, string edge) => canvas.Box(r.X, r.Y, r.Width, r.Height, fill, edge, 4);
}
