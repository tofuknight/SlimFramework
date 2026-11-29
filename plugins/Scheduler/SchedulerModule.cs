using SlimFramework;
using SlimFramework.Flow;

namespace SlimFramework.Scheduler;

/// <summary>
/// 帧驱动定时器模块。基于 <see cref="ITickable"/> 推进，可在回调内安全增删或取消任务。
/// 若 <see cref="SlimApp"/> 已注册 <see cref="FlowMachine"/>，暂停时自动暂停未标记 <c>ignorePause</c> 的任务。
/// </summary>
public sealed class SchedulerModule : IModule, ITickable
{
    private readonly List<ScheduledTask> _tasks = new();
    private readonly List<ScheduledTask> _pendingAdd = new();
    private FlowMachine? _flow;
    private bool _ticking;

    /// <summary>当前活跃（未完成且未取消）的任务数。</summary>
    public int ActiveCount
    {
        get
        {
            var count = 0;
            for (var i = 0; i < _tasks.Count; i++)
            {
                if (_tasks[i].IsActive)
                    count++;
            }

            for (var i = 0; i < _pendingAdd.Count; i++)
            {
                if (_pendingAdd[i].IsActive)
                    count++;
            }

            return count;
        }
    }

    public void Init(SlimApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.TryGet(out _flow);
    }

    public void Shutdown()
    {
        CancelAll();
        _flow = null;
    }

    /// <summary>延迟 <paramref name="delaySeconds"/> 秒后执行一次。<c>0</c> 表示下一次满足条件的帧执行。</summary>
    public ScheduledTaskHandle After(double delaySeconds, Action callback, bool ignorePause = false)
    {
        if (!double.IsFinite(delaySeconds) || delaySeconds < 0d)
            throw new ArgumentOutOfRangeException(nameof(delaySeconds), delaySeconds, "延迟时间必须为非负有限数。");
        ArgumentNullException.ThrowIfNull(callback);

        var task = new ScheduledTask(delaySeconds, 0d, callback, ignorePause);
        Enqueue(task);
        return new ScheduledTaskHandle(task);
    }

    /// <summary>每 <paramref name="intervalSeconds"/> 秒重复执行一次。</summary>
    public ScheduledTaskHandle Every(
        double intervalSeconds,
        Action callback,
        bool ignorePause = false,
        bool invokeImmediately = false)
    {
        if (!double.IsFinite(intervalSeconds) || intervalSeconds <= 0d)
            throw new ArgumentOutOfRangeException(nameof(intervalSeconds), intervalSeconds, "间隔时间必须大于 0。");
        ArgumentNullException.ThrowIfNull(callback);

        var task = new ScheduledTask(intervalSeconds, intervalSeconds, callback, ignorePause);
        Enqueue(task);
        if (invokeImmediately && task.IsActive)
            callback();
        return new ScheduledTaskHandle(task);
    }

    /// <summary>取消全部挂起任务。</summary>
    public void CancelAll()
    {
        for (var i = 0; i < _tasks.Count; i++)
            _tasks[i].Cancel();
        for (var i = 0; i < _pendingAdd.Count; i++)
            _pendingAdd[i].Cancel();
        if (!_ticking)
        {
            _tasks.Clear();
            _pendingAdd.Clear();
        }
    }

    public void Tick(double delta)
    {
        if (!double.IsFinite(delta) || delta <= 0d)
            return;

        FlushPending();
        if (_tasks.Count == 0)
            return;

        var paused = _flow?.IsPaused == true;
        _ticking = true;
        try
        {
            for (var i = 0; i < _tasks.Count; i++)
            {
                var task = _tasks[i];
                if (!task.IsActive)
                    continue;
                if (paused && !task.IgnorePause)
                    continue;

                task.RemainingSeconds -= delta;
                if (task.RemainingSeconds > 0d)
                    continue;

                if (task.IsRepeating)
                {
                    // 保留小余数防漂移；若单帧卡顿超过一个周期，重置为完整周期防单帧雪崩。
                    task.RemainingSeconds += task.IntervalSeconds;
                    if (task.RemainingSeconds <= 0d)
                        task.RemainingSeconds = task.IntervalSeconds;
                }
                else
                {
                    task.Complete();
                }

                task.Callback();
            }
        }
        finally
        {
            _ticking = false;
            Compact();
            FlushPending();
        }
    }

    private void Enqueue(ScheduledTask task)
    {
        if (_ticking)
            _pendingAdd.Add(task);
        else
            _tasks.Add(task);
    }

    private void FlushPending()
    {
        if (_pendingAdd.Count == 0)
            return;
        for (var i = 0; i < _pendingAdd.Count; i++)
        {
            var task = _pendingAdd[i];
            if (task.IsActive)
                _tasks.Add(task);
        }

        _pendingAdd.Clear();
    }

    private void Compact()
    {
        for (var i = _tasks.Count - 1; i >= 0; i--)
        {
            if (!_tasks[i].IsActive)
                _tasks.RemoveAt(i);
        }
    }
}
