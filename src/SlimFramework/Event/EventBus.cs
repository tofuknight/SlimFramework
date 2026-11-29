namespace SlimFramework.Event;

/// <summary>事件标记。载荷用 readonly record struct 即可。</summary>
public interface IEvent
{
}

/// <summary>按载荷类型广播。发布时使用快照；订阅未变更时复用快照，避免每次发布分配。</summary>
public sealed class EventBus
{
    private readonly Dictionary<Type, HandlerList> _handlers = new();

    public IDisposable Subscribe<T>(Action<T> handler) where T : IEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        var list = GetOrCreate(typeof(T));
        list.Add(handler);
        return new Subscription(() => list.Remove(handler));
    }

    public void Publish<T>(T payload) where T : IEvent
    {
        if (!_handlers.TryGetValue(typeof(T), out var list))
            return;

        var snapshot = list.GetSnapshot();
        for (var i = 0; i < snapshot.Length; i++)
            ((Action<T>)snapshot[i])(payload);
    }

    public void Clear() => _handlers.Clear();

    private HandlerList GetOrCreate(Type key)
    {
        if (!_handlers.TryGetValue(key, out var list))
        {
            list = new HandlerList();
            _handlers[key] = list;
        }

        return list;
    }

    private sealed class HandlerList
    {
        private readonly List<Delegate> _items = new();
        private Delegate[] _snapshot = Array.Empty<Delegate>();
        private bool _dirty;

        public void Add(Delegate handler)
        {
            _items.Add(handler);
            _dirty = true;
        }

        public void Remove(Delegate handler)
        {
            if (_items.Remove(handler))
                _dirty = true;
        }

        public Delegate[] GetSnapshot()
        {
            if (_dirty)
            {
                _snapshot = _items.Count == 0 ? Array.Empty<Delegate>() : _items.ToArray();
                _dirty = false;
            }

            return _snapshot;
        }
    }

    private sealed class Subscription : IDisposable
    {
        private Action? _unsubscribe;

        public Subscription(Action unsubscribe) => _unsubscribe = unsubscribe;

        public void Dispose()
        {
            _unsubscribe?.Invoke();
            _unsubscribe = null;
        }
    }
}
