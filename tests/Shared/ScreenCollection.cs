using Sarv.Proof;

namespace Sarv.Tests;

/// <summary>For tests that show windows, read the screen or use sound: put [Collection(ScreenCollection.Name)] on the class.</summary>
[CollectionDefinition(Name)]
public sealed class ScreenCollection : ICollectionFixture<ScreenCollection.Turn>
{
    public const string Name = "The real screen";

    public sealed class Turn : IDisposable
    {
        private readonly IDisposable _turn = ScreenTurn.Take(typeof(ScreenCollection).Assembly.GetName().Name!);

        public void Dispose() => _turn.Dispose();
    }
}
