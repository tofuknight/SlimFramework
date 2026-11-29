namespace SlimFramework.NodePool;

/// <summary>
/// 纯 C# 池容量与闲置栈内核（无 Godot 依赖），用于稳定封装上限、失效跳过和清空逻辑。
/// </summary>
internal sealed class PoolBucket<T> where T : class
{
    private readonly Stack<T> _idle = new();
    private int _maxCount;

    public PoolBucket(int maxCount)
    {
        if (maxCount < 0)
            throw new ArgumentOutOfRangeException(nameof(maxCount), maxCount, "池上限不能为负数。");
        _maxCount = maxCount;
    }

    public int MaxCount
    {
        get => _maxCount;
        set
        {
            if (value < 0)
                throw new ArgumentOutOfRangeException(nameof(value), value, "池上限不能为负数。");
            _maxCount = value;
        }
    }

    public int IdleCount => _idle.Count;

    public bool TryPopValid(Func<T, bool> isValid, out T? item)
    {
        while (_idle.Count > 0)
        {
            var candidate = _idle.Pop();
            if (isValid(candidate))
            {
                item = candidate;
                return true;
            }
        }

        item = null;
        return false;
    }

    /// <summary>若未达容量上限则压入闲置栈并返回 true；否则返回 false，由调用方销毁。</summary>
    public bool TryPush(T item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (_idle.Count >= _maxCount)
            return false;
        _idle.Push(item);
        return true;
    }

    public void TrimToMax(Action<T> onDiscard)
    {
        while (_idle.Count > _maxCount)
            onDiscard(_idle.Pop());
    }

    public void Drain(Action<T> onDiscard)
    {
        while (_idle.Count > 0)
            onDiscard(_idle.Pop());
    }
}
