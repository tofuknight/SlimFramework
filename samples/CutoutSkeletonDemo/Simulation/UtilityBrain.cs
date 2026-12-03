namespace SlimFramework.CutoutSkeletonDemo.Simulation;

/// <summary>效用大脑可选行为枚举（原子攻击/硬直与死亡倒下由外层执行器托管）。</summary>
internal enum BehaviorKind
{
    Wander,
    Hover,
    ThreatDisplay,
    Hunt,
    Retaliate,
    Flee,
    Forage,
    Disengage
}

/// <summary>传给所有行为模块的只读上下文视图。</summary>
internal readonly record struct FishBrainContext(
    CombatFish Self,
    FishArena Arena,
    TankRules Rules)
{
    public StatSheet Stats => Self.Stats;

    public FishBlackboard Memory => Self.Blackboard;

    public FishSenseSnapshot Sense => Self.Sense;

    public FishLocomotion Locomotion => Self.Locomotion;

    public AttackExecutor Attack => Self.Attack;

    public FishPresenter Presenter => Self.Presenter;
}

/// <summary>
/// 独立可插拔的鱼类行为接口：自行打分、进入清理、每帧驱动与退出清理。
/// </summary>
internal interface IFishBehavior
{
    BehaviorKind Kind { get; }

    /// <summary>进入后的最小承诺时间（秒），抑制相近分数来回抖动。</summary>
    float MinCommitSeconds { get; }

    /// <summary>当前激活时附加的惯性加分，保证行为连贯。</summary>
    float InertiaBonus { get; }

    /// <summary>返回当前情境效用分（&lt;= 0 表示不可执行）。</summary>
    float Evaluate(FishBrainContext ctx);

    void OnEnter(FishBrainContext ctx);

    void Tick(FishBrainContext ctx, double dt);

    void OnExit(FishBrainContext ctx);
}

/// <summary>
/// 效用 AI 仲裁器（Utility AI）：
/// 每帧对全部已注册的 <see cref="IFishBehavior"/> 评估打分，结合惯性加分与最小承诺时间切换赢家；
/// 当出现紧急高分行为（如受惊逃逸、受击反击、一击脱离，分差 >= EmergencyOverrideMargin）时允许立刻打断。
/// </summary>
internal sealed class UtilityBrain
{
    private const float EmergencyOverrideMargin = 15f;

    private readonly IReadOnlyList<IFishBehavior> _behaviors;
    private IFishBehavior? _active;
    private double _activeElapsed;

    public UtilityBrain(IReadOnlyList<IFishBehavior> behaviors)
    {
        _behaviors = behaviors;
    }

    public BehaviorKind CurrentKind => _active?.Kind ?? BehaviorKind.Wander;

    public void Tick(FishBrainContext ctx, double dt)
    {
        SelectAndSwitch(ctx);
        if (_active == null)
            return;
        _activeElapsed += dt;
        _active.Tick(ctx, dt);
    }

    /// <summary>在动作片段结束或被威慑退让的同一帧立刻重新仲裁，消除一帧延迟。</summary>
    public void ReevaluateImmediate(FishBrainContext ctx) =>
        SelectAndSwitch(ctx);

    /// <summary>进入原子动作（攻击/受击硬直/吃肉）或死亡时挂起当前行为并触发 OnExit 清理。</summary>
    public void SuspendForAction(FishBrainContext ctx)
    {
        if (_active == null)
            return;
        _active.OnExit(ctx);
        _active = null;
        _activeElapsed = 0d;
    }

    private void SelectAndSwitch(FishBrainContext ctx)
    {
        IFishBehavior? best = null;
        var bestScore = float.NegativeInfinity;
        var activeRawScore = 0f;
        var activeEffectiveScore = 0f;

        for (var i = 0; i < _behaviors.Count; i++)
        {
            var candidate = _behaviors[i];
            var raw = candidate.Evaluate(ctx);
            var isCurrent = ReferenceEquals(candidate, _active);
            if (isCurrent)
            {
                activeRawScore = raw;
                activeEffectiveScore = raw > 0f ? raw + candidate.InertiaBonus : 0f;
            }

            if (raw <= 0f)
                continue;

            var effective = isCurrent ? raw + candidate.InertiaBonus : raw;
            if (effective > bestScore)
            {
                bestScore = effective;
                best = candidate;
            }
        }

        if (ReferenceEquals(best, _active))
            return;

        // 仍在最小承诺期内且当前行为依然有效时，只有明显紧急的高分行为才能抢占
        if (_active != null
            && activeRawScore > 0f
            && _activeElapsed < _active.MinCommitSeconds
            && bestScore < activeEffectiveScore + EmergencyOverrideMargin)
        {
            return;
        }

        _active?.OnExit(ctx);
        _active = best;
        _activeElapsed = 0d;
        _active?.OnEnter(ctx);
    }
}
