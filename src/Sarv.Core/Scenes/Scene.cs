using Sarv.Core.Script;

namespace Sarv.Core.Scenes;

/// <summary>Everything drawn, oldest first. Use it from one thread.</summary>
public sealed class Scene
{
    // Replaced rather than changed, so a list handed out earlier stays as it was.
    private SceneItem[] _items = [];

    public event Action? Changed;

    public IReadOnlyList<SceneItem> Items => _items;

    public SceneItem Add(Guid answerId, ScriptCommand command, Anchor? anchor)
    {
        var item = new SceneItem(Guid.NewGuid(), answerId, command, anchor);
        Replace([.. _items, item]);
        return item;
    }

    /// <summary>Removes every drawing of the newest answer. Returns false when there is nothing to remove.</summary>
    public bool UndoLastAnswer()
    {
        if (_items.Length == 0)
        {
            return false;
        }

        var last = _items[^1].AnswerId;
        Replace([.. _items.Where(i => i.AnswerId != last)]);
        return true;
    }

    public void Clear()
    {
        if (_items.Length > 0)
        {
            Replace([]);
        }
    }

    internal static Scene Of(IEnumerable<SceneItem> items) => new() { _items = [.. items] };

    private void Replace(SceneItem[] items)
    {
        _items = items;
        Changed?.Invoke();
    }
}
