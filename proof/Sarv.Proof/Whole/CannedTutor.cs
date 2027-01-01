using System.Runtime.CompilerServices;
using Sarv.Core.Geometry;
using Sarv.Core.Script;
using Sarv.Core.Teaching;

namespace Sarv.Proof.Whole;

/// <summary>Gives a prepared answer about the plant cell, about as fast as an AI does. Nothing is sent.</summary>
internal sealed class CannedTutor : ITutor
{
    /// <summary>Set to the page's position in the picture, where the parts then are higher up.</summary>
    public int Position { get; set; }

    public Task PrepareAsync(bool forBoard, CancellationToken ct) => Task.CompletedTask;

    public async IAsyncEnumerable<ScriptCommand> AskAsync(TutorQuestion question, [EnumeratorCancellation] CancellationToken ct)
    {
        await Task.Delay(1500, ct);
        var map = question.Picture.Map;
        yield return new Say("This is the nucleus.");
        await Task.Delay(120, ct);
        yield return Around("nucleus");
        await Task.Delay(120, ct);
        yield return new Say("And here is the large vacuole, which holds water.");
        await Task.Delay(120, ct);
        yield return Around("vacuole");
        yield return Around("mitochondri");

        Circle Around(string name)
        {
            var place = PlantCell.Named(name)!.Places[0];
            var (x, y) = (map.ImageWidth / map.Monitor.Width, map.ImageHeight / map.Monitor.Height);
            var middle = new Pt((place.X + (place.Width / 2)) * x, (place.Y - Position + (place.Height / 2)) * y);
            return new(middle, place.Width / 2 * x, place.Height / 2 * y, name, null);
        }
    }

    public ValueTask DisposeAsync() => default;
}
