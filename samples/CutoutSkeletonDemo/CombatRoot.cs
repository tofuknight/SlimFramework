using Godot;
using SlimFramework;
using SlimFramework.CutoutSkeleton;
using SlimFramework.GodotAdapter;

namespace SlimFramework.CutoutSkeletonDemo;

/// <summary>
/// 对战场景入口。插件仍在 <c>base.Configure</c> 之后 <c>Use</c>，不写进 SlimBootstrap。
/// <see cref="SlimBootstrap"/> 默认保持 Always，这样暂停时仍能收到重开、继续并驱动其他帧更新；
/// 鱼节点是 Pausable，<see cref="CutoutSkeletonModule"/> 按 <c>CanProcess</c> 自动停住其摆动。
/// </summary>
public partial class CombatRoot : SlimBootstrap
{
    private FishArena? _arena;

    protected override void Configure(SlimApp app)
    {
        base.Configure(app);
        app.Use(new CutoutSkeletonPlugin());
    }

    protected override void OnAppReady()
    {
        var app = App ?? throw new InvalidOperationException("SlimApp 尚未挂上。");
        _arena = new FishArena(this, app);
        _arena.Start();
    }

    public override void _Process(double delta)
    {
        base._Process(delta);
        _arena?.OnProcess(delta);
    }

    public override void _UnhandledInput(InputEvent @event) => _arena?.OnInput(@event);
}
