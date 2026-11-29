namespace SlimFramework;

/// <summary>每帧回调列表。回调内增删不会影响本轮遍历；列表未变更时复用快照，避免每帧分配。</summary>
public sealed class TickList
{
    private readonly List<ITickable> _items = new();
    private ITickable[] _snapshot = Array.Empty<ITickable>();
    private bool _dirty;

    public void Add(ITickable tickable)
    {
        ArgumentNullException.ThrowIfNull(tickable);
        if (!_items.Contains(tickable))
        {
            _items.Add(tickable);
            _dirty = true;
        }
    }

    public void Remove(ITickable tickable)
    {
        if (_items.Remove(tickable))
            _dirty = true;
    }

    public void Tick(double delta)
    {
        if (_dirty)
        {
            _snapshot = _items.Count == 0 ? Array.Empty<ITickable>() : _items.ToArray();
            _dirty = false;
        }

        var snapshot = _snapshot;
        for (var i = 0; i < snapshot.Length; i++)
            snapshot[i].Tick(delta);
    }
}
