namespace SlimFramework.Scheduler;

/// <summary>定时任务句柄。重复调用 <see cref="Cancel"/> 是幂等安全的。</summary>
public readonly struct ScheduledTaskHandle
{
    private readonly ScheduledTask? _task;

    internal ScheduledTaskHandle(ScheduledTask task) => _task = task;

    /// <summary>任务是否仍处于待执行状态。</summary>
    public bool IsActive => _task is { IsActive: true };

    /// <summary>取消该任务。任务已完成或已取消时无效果。</summary>
    public void Cancel() => _task?.Cancel();
}

internal sealed class ScheduledTask
{
    public ScheduledTask(double remainingSeconds, double intervalSeconds, Action callback, bool ignorePause)
    {
        RemainingSeconds = remainingSeconds;
        IntervalSeconds = intervalSeconds;
        Callback = callback;
        IgnorePause = ignorePause;
    }

    public double RemainingSeconds { get; set; }

    public double IntervalSeconds { get; }

    public bool IsRepeating => IntervalSeconds > 0d;

    public Action Callback { get; }

    public bool IgnorePause { get; }

    public bool IsActive { get; private set; } = true;

    public void Cancel() => IsActive = false;

    public void Complete() => IsActive = false;
}
