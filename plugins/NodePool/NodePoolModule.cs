using Godot;
using SlimFramework;
using SlimFramework.GodotAdapter;

namespace SlimFramework.NodePool;

/// <summary>
/// 按场景路径（<c>res://</c> / <c>uid://</c>）复用 <see cref="PackedScene"/> 实例。
/// 每个路径共用一份 <see cref="AssetTicket{T}"/>，归还时节点离树保存，不参与帧更新与绘制；
/// 清空或 <see cref="Shutdown"/> 时显式释放离树节点和资源票据。
/// </summary>
public sealed class NodePoolModule : IModule
{
    private readonly GodotAssetLoader _assets;
    private readonly Dictionary<string, ScenePool> _pools = new(StringComparer.Ordinal);
    private readonly Dictionary<Node, string> _activeLoans = new();
    private int _defaultMaxPerScene;

    public NodePoolModule(GodotAssetLoader assets, int defaultMaxPerScene = 64)
    {
        ArgumentNullException.ThrowIfNull(assets);
        if (defaultMaxPerScene < 0)
            throw new ArgumentOutOfRangeException(nameof(defaultMaxPerScene), defaultMaxPerScene, "单场景默认池上限不能为负数。");
        _assets = assets;
        _defaultMaxPerScene = defaultMaxPerScene;
    }

    public int DefaultMaxPerScene
    {
        get => _defaultMaxPerScene;
        set
        {
            if (value < 0)
                throw new ArgumentOutOfRangeException(nameof(value), value, "单场景默认池上限不能为负数。");
            _defaultMaxPerScene = value;
        }
    }

    /// <summary>当前池中所有闲置节点总数。</summary>
    public int PooledCount
    {
        get
        {
            var total = 0;
            foreach (var pool in _pools.Values)
                total += pool.Bucket.IdleCount;
            return total;
        }
    }

    /// <summary>当前已租出、尚未归还的节点总数。</summary>
    public int ActiveLoanCount => _activeLoans.Count;

    public int GetPooledCount(string scenePath) =>
        _pools.TryGetValue(scenePath, out var pool) ? pool.Bucket.IdleCount : 0;

    public void Init(SlimApp app)
    {
    }

    public void Shutdown()
    {
        foreach (var pool in _pools.Values)
        {
            pool.Bucket.Drain(FreeDetached);
            pool.Ticket.Dispose();
        }

        _pools.Clear();
        _activeLoans.Clear();
    }

    /// <summary>为指定场景预热实例化若干节点并缓存至池中。</summary>
    public void Prewarm(string scenePath, int count, int? maxCount = null)
    {
        if (string.IsNullOrWhiteSpace(scenePath))
            throw new ArgumentException("场景路径不能为空。", nameof(scenePath));
        if (count < 0)
            throw new ArgumentOutOfRangeException(nameof(count), count, "预热数量不能为负数。");
        if (maxCount is < 0)
            throw new ArgumentOutOfRangeException(nameof(maxCount), maxCount.Value, "池上限不能为负数。");

        var pool = GetOrCreatePool(scenePath, maxCount);
        if (maxCount.HasValue)
        {
            pool.Bucket.MaxCount = maxCount.Value;
            pool.Bucket.TrimToMax(FreeDetached);
        }

        var target = Math.Min(count, pool.Bucket.MaxCount);
        while (pool.Bucket.IdleCount < target)
        {
            var node = pool.Ticket.Asset.Instantiate();
            if (!pool.Bucket.TryPush(node))
            {
                FreeDetached(node);
                break;
            }
        }
    }

    /// <summary>租出一个节点并挂到 <paramref name="parent"/> 下。若实现 <see cref="IPoolable"/> 则触发 <see cref="IPoolable.OnRent"/>。</summary>
    public T Rent<T>(string scenePath, Node parent) where T : Node
    {
        if (string.IsNullOrWhiteSpace(scenePath))
            throw new ArgumentException("场景路径不能为空。", nameof(scenePath));
        ArgumentNullException.ThrowIfNull(parent);

        var pool = GetOrCreatePool(scenePath, maxCount: null);
        T? result = null;
        while (pool.Bucket.TryPopValid(static n => GodotObject.IsInstanceValid(n), out var cached))
        {
            if (cached is T typed)
            {
                result = typed;
                break;
            }

            FreeDetached(cached!);
        }

        if (result == null)
        {
            var created = pool.Ticket.Asset.Instantiate();
            if (created is not T typed)
            {
                FreeDetached(created);
                throw new InvalidOperationException($"场景根节点不是 {typeof(T).Name}: {scenePath}");
            }

            result = typed;
        }

        pool.ActiveCount++;
        _activeLoans[result] = scenePath;
        parent.AddChild(result);
        if (result is IPoolable poolable)
            poolable.OnRent();
        return result;
    }

    /// <summary>归还由本池租出的节点。归还非本池节点或重复归还时抛异常。</summary>
    public void Return(Node instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        if (!TryReturn(instance))
            throw new InvalidOperationException("该节点不是由当前 NodePoolModule 租出，或已经被归还。");
    }

    /// <summary>尝试归还节点。非本池租出或重复归还时返回 false。</summary>
    public bool TryReturn(Node instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        if (!_activeLoans.Remove(instance, out var scenePath))
            return false;

        _pools.TryGetValue(scenePath, out var pool);
        if (pool != null && pool.ActiveCount > 0)
            pool.ActiveCount--;

        if (!GodotObject.IsInstanceValid(instance))
        {
            ReleasePoolIfIdleAndRetired(scenePath, pool);
            return true;
        }

        if (instance is IPoolable poolable)
            poolable.OnReturn();

        instance.GetParent()?.RemoveChild(instance);

        if (pool != null && !pool.Retired && pool.Bucket.TryPush(instance))
            return true;

        FreeDetached(instance);
        ReleasePoolIfIdleAndRetired(scenePath, pool);
        return true;
    }

    /// <summary>清理已被外部销毁的租出记录，并释放已退休且无活跃引用的场景票据。返回清理条数。</summary>
    public int PruneDeadLoans()
    {
        if (_activeLoans.Count == 0)
            return 0;

        List<(Node Node, string Path)>? dead = null;
        foreach (var pair in _activeLoans)
        {
            if (!GodotObject.IsInstanceValid(pair.Key))
                (dead ??= new()).Add((pair.Key, pair.Value));
        }

        if (dead == null)
            return 0;

        for (var i = 0; i < dead.Count; i++)
        {
            var (node, path) = dead[i];
            _activeLoans.Remove(node);
            if (_pools.TryGetValue(path, out var pool))
            {
                if (pool.ActiveCount > 0)
                    pool.ActiveCount--;
                ReleasePoolIfIdleAndRetired(path, pool);
            }
        }

        return dead.Count;
    }

    /// <summary>清空指定场景的所有闲置节点；若无活跃租出节点，同时释放场景资源引用。</summary>
    public void Clear(string scenePath)
    {
        PruneDeadLoans();
        if (!_pools.TryGetValue(scenePath, out var pool))
            return;

        pool.Bucket.Drain(FreeDetached);
        if (pool.ActiveCount == 0)
        {
            pool.Ticket.Dispose();
            _pools.Remove(scenePath);
        }
        else
        {
            pool.Retired = true;
        }
    }

    /// <summary>清空全部场景的闲置节点。</summary>
    public void ClearAll()
    {
        PruneDeadLoans();
        foreach (var path in _pools.Keys.ToArray())
            Clear(path);
    }

    private ScenePool GetOrCreatePool(string scenePath, int? maxCount)
    {
        if (_pools.TryGetValue(scenePath, out var existing))
        {
            existing.Retired = false;
            return existing;
        }

        var ticket = _assets.LoadTicket<PackedScene>(scenePath);
        var limit = maxCount ?? _defaultMaxPerScene;
        var created = new ScenePool(ticket, new PoolBucket<Node>(limit));
        _pools[scenePath] = created;
        return created;
    }

    private void ReleasePoolIfIdleAndRetired(string scenePath, ScenePool? pool)
    {
        if (pool == null || !pool.Retired || pool.ActiveCount > 0 || pool.Bucket.IdleCount > 0)
            return;
        pool.Ticket.Dispose();
        _pools.Remove(scenePath);
    }

    private static void FreeDetached(Node node)
    {
        if (!GodotObject.IsInstanceValid(node))
            return;
        if (node.IsInsideTree())
            node.QueueFree();
        else
            node.Free();
    }

    private sealed class ScenePool
    {
        public ScenePool(AssetTicket<PackedScene> ticket, PoolBucket<Node> bucket)
        {
            Ticket = ticket;
            Bucket = bucket;
        }

        public AssetTicket<PackedScene> Ticket { get; }
        public PoolBucket<Node> Bucket { get; }
        public int ActiveCount { get; set; }
        public bool Retired { get; set; }
    }
}
