using SlimFramework;

namespace SlimFramework.Scheduler;

/// <summary>
/// 可选帧驱动定时器插件（纯 C#，无 Godot 依赖）。
/// 游戏在 <c>base.Configure</c> 之后 <c>Use</c>，不进 SlimBootstrap 默认列表。
/// </summary>
public sealed class SchedulerPlugin : IPlugin
{
    public string Id => "scheduler";

    public void Register(SlimApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.Add(new SchedulerModule());
    }
}
