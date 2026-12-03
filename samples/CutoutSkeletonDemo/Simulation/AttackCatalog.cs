using Godot;

namespace SlimFramework.CutoutSkeletonDemo.Simulation;

internal enum ImpactVfxKind
{
    Bite,
    Lunge,
    TailSwipe
}

/// <summary>
/// 单一攻击招式的纯数据配置：动作片段、触发条件、前摇与突进运动、命中窗口、伤害/击退属性、
/// 打断与霸体、顿帧震动以及一击脱离参数。
/// </summary>
internal sealed class AttackMoveDef
{
    public required string Id { get; init; }

    public required string ClipName { get; init; }

    public required ImpactVfxKind ImpactVfx { get; init; }

    // --- 招式抽取与触发 ---
    public required StatId PreferenceStat { get; init; }

    public required StatId TriggerRangeStat { get; init; }

    public float TriggerMinDot { get; init; }

    public float TriggerMaxDot { get; init; } = 1.01f;

    /// <summary>作为侧后反制招式时，只要敌人在侧后有效射程与弧度内即可优先触发（如甩尾）。</summary>
    public bool IsRearCounter { get; init; }

    /// <summary>作为中距离突进招式时，要求距离大于基础近身咬合距离的一定比例。</summary>
    public float MinBiteRangeRatio { get; init; }

    // --- 动作期运动轮廓 ---
    public bool TrackTargetPitch { get; init; } = true;

    public double WindupEndProgress { get; init; }

    public float WindupSpeed { get; init; }

    public Vector2? WindupSquash { get; init; }

    public float WindupSquashDuration { get; init; } = 0.10f;

    public double SurgeEndProgress { get; init; } = 1.0d;

    /// <summary>若 &gt; 0，按该速度 × DashSpeedScale（受基因与伤势共同影响）作为突进速度。</summary>
    public float FixedDashSpeed { get; init; }

    /// <summary>若 FixedDashSpeed == 0，按 MinForwardSpeed 倍率与保底值平滑前探（如撕咬）。</summary>
    public float SurgeMinSpeedMultiplier { get; init; } = 0.85f;

    public float SurgeSpeedFloor { get; init; }

    public float RecoveryMinSpeedMultiplier { get; init; } = 0.85f;

    public float VelocityLerpRate { get; init; } = 4f;

    public double SurgeSquashEndProgress { get; init; }

    public Vector2? SurgeSquash { get; init; }

    public float SurgeSquashDuration { get; init; } = 0.14f;

    public bool EmitDashStreaks { get; init; }

    public double DashStreakEndProgress { get; init; } = 0.72d;

    public float DashStreakInterval { get; init; } = 0.055f;

    // --- 命中判定与反馈 ---
    public double ActiveStartProgress { get; init; }

    public double ActiveEndProgress { get; init; }

    public float HitMinDot { get; init; }

    public float HitMaxDot { get; init; } = 1.01f;

    public required StatId HitReachStat { get; init; }

    public required StatId DamageStat { get; init; }

    public float KnockbackBase { get; init; }

    public required StatId KnockbackScaleStat { get; init; }

    /// <summary>碰撞点与攻击者反坐力的轴向符号：+1 朝吻端（咬/撞），-1 朝尾端（甩尾）。</summary>
    public float ContactAxisSign { get; init; } = 1f;

    /// <summary>此招命中时是否能打断受击方正在执行的非霸体动作。</summary>
    public bool CanInterruptTarget { get; init; }

    /// <summary>若配置了霸体属性且该属性值 >= 0.5，执行此招期间自身免疫打断。</summary>
    public StatId? SuperArmorStat { get; init; }

    public float VictimHitstop { get; init; } = 0.05f;

    public float AttackerHitstop { get; init; } = 0.045f;

    public float KillHitstop { get; init; } = 0.095f;

    public float VictimShake { get; init; } = 4f;

    public float AttackerRecoilSpeed { get; init; } = 120f;

    public double? WhiffCooldown { get; init; }

    public float DisengageDistance { get; init; } = 155f;

    public double DisengageMinSeconds { get; init; } = 0.52d;

    public double DisengageExtraSeconds { get; init; } = 0.22d;
}

/// <summary>纯数据驱动的招式目录：按基因偏好加权抽招，并严格依据各招式的射程与弧度匹配出手。</summary>
internal sealed class AttackCatalog
{
    private readonly IReadOnlyList<AttackMoveDef> _moves;
    private readonly Dictionary<string, AttackMoveDef> _byClip;

    public static AttackCatalog Default { get; } = CreateDefault();

    public AttackCatalog(IEnumerable<AttackMoveDef> moves)
    {
        var list = new List<AttackMoveDef>(moves);
        _moves = list;
        _byClip = new Dictionary<string, AttackMoveDef>(StringComparer.Ordinal);
        foreach (var move in list)
            _byClip[move.ClipName] = move;
    }

    public IReadOnlyList<AttackMoveDef> Moves => _moves;

    public AttackMoveDef? FindByClip(string clipName) =>
        _byClip.TryGetValue(clipName, out var move) ? move : null;

    public AttackMoveDef RollPlannedMove(StatSheet stats, Random random)
    {
        var total = 0f;
        for (var i = 0; i < _moves.Count; i++)
            total += MathF.Max(0.01f, stats.Get(_moves[i].PreferenceStat));

        var roll = (float)random.NextDouble() * total;
        var cursor = 0f;
        for (var i = 0; i < _moves.Count; i++)
        {
            cursor += MathF.Max(0.01f, stats.Get(_moves[i].PreferenceStat));
            if (roll <= cursor)
                return _moves[i];
        }

        return _moves[0];
    }

    /// <summary>
    /// 完全由 <see cref="AttackMoveDef"/> 驱动的出手匹配：
    /// 1. 侧后方反制招式（命中弧度在侧后）优先反打身后/侧后目标；
    /// 2. 预定主攻招式满足自身距离与弧度条件时立刻出手；
    /// 3. 兜底匹配任意满足当前距离与弧度的非反制招式（如预定冲撞但已贴脸则自动近身咬合，不写死片段名，也不在正前空甩尾）。
    /// </summary>
    public AttackMoveDef? MatchTriggerMove(
        StatSheet attackerStats,
        float targetBodyHalfLength,
        float dist,
        float facingDot,
        AttackMoveDef? plannedMove)
    {
        var biteMax = attackerStats.Get(StatId.BiteReach) + targetBodyHalfLength;

        // 1. 侧后反制招式（仅当目标真的落在其触发弧度内）
        for (var i = 0; i < _moves.Count; i++)
        {
            var move = _moves[i];
            if (move.IsRearCounter && MatchesTrigger(move, attackerStats, targetBodyHalfLength, biteMax, dist, facingDot))
                return move;
        }

        // 2. 预定主攻招式（严格遵守自身触发距离、最小距离比与弧度）
        if (plannedMove != null && MatchesTrigger(plannedMove, attackerStats, targetBodyHalfLength, biteMax, dist, facingDot))
            return plannedMove;

        // 3. 兜底匹配当前姿态可直接命中的贴身近战招式（仅限无最小距离门槛的近身招，不抢跑预定近身攻击的突进段）
        for (var i = 0; i < _moves.Count; i++)
        {
            var move = _moves[i];
            if (!move.IsRearCounter
                && move.MinBiteRangeRatio <= 0f
                && MatchesTrigger(move, attackerStats, targetBodyHalfLength, biteMax, dist, facingDot))
                return move;
        }

        return null;
    }

    private static bool MatchesTrigger(
        AttackMoveDef move,
        StatSheet attackerStats,
        float targetBodyHalfLength,
        float biteMax,
        float dist,
        float facingDot)
    {
        if (facingDot < move.TriggerMinDot || facingDot > move.TriggerMaxDot)
            return false;
        var maxRange = attackerStats.Get(move.TriggerRangeStat) + targetBodyHalfLength;
        if (dist > maxRange)
            return false;
        if (move.MinBiteRangeRatio > 0f && dist <= biteMax * move.MinBiteRangeRatio)
            return false;
        return true;
    }

    private static AttackCatalog CreateDefault() => new(
    [
        new AttackMoveDef
        {
            Id = "bite",
            ClipName = OpenOceanFish.BiteClip,
            ImpactVfx = ImpactVfxKind.Bite,
            PreferenceStat = StatId.BitePreference,
            TriggerRangeStat = StatId.BiteReach,
            TriggerMinDot = 0.40f,
            TriggerMaxDot = 1.01f,
            TrackTargetPitch = true,
            SurgeEndProgress = 0.52d,
            SurgeMinSpeedMultiplier = 1.45f,
            SurgeSpeedFloor = 125f,
            RecoveryMinSpeedMultiplier = 0.85f,
            VelocityLerpRate = 10f,
            ActiveStartProgress = 0.34d,
            ActiveEndProgress = 0.62d,
            HitMinDot = 0.30f,
            HitMaxDot = 1.01f,
            HitReachStat = StatId.BiteReach,
            DamageStat = StatId.BiteDamage,
            KnockbackBase = 340f,
            KnockbackScaleStat = StatId.Mass,
            ContactAxisSign = 1f,
            CanInterruptTarget = false,
            VictimHitstop = 0.050f,
            AttackerHitstop = 0.045f,
            KillHitstop = 0.095f,
            VictimShake = 3.8f,
            AttackerRecoilSpeed = 135f
        },
        new AttackMoveDef
        {
            Id = "lunge",
            ClipName = OpenOceanFish.LungeClip,
            ImpactVfx = ImpactVfxKind.Lunge,
            PreferenceStat = StatId.LungePreference,
            TriggerRangeStat = StatId.LungeTriggerRange,
            TriggerMinDot = 0.58f,
            TriggerMaxDot = 1.01f,
            MinBiteRangeRatio = 0.85f,
            TrackTargetPitch = true,
            WindupEndProgress = 0.24d,
            WindupSpeed = -58f,
            WindupSquash = new Vector2(0.88f, 1.12f),
            WindupSquashDuration = 0.10f,
            SurgeEndProgress = 0.86d,
            FixedDashSpeed = 305f,
            RecoveryMinSpeedMultiplier = 0.90f,
            VelocityLerpRate = 5f,
            SurgeSquashEndProgress = 0.34d,
            SurgeSquash = new Vector2(1.16f, 0.88f),
            SurgeSquashDuration = 0.14f,
            EmitDashStreaks = true,
            DashStreakEndProgress = 0.72d,
            DashStreakInterval = 0.055f,
            ActiveStartProgress = 0.24d,
            ActiveEndProgress = 0.78d,
            HitMinDot = 0.20f,
            HitMaxDot = 1.01f,
            HitReachStat = StatId.LungeHitReach,
            DamageStat = StatId.LungeDamage,
            KnockbackBase = 680f,
            KnockbackScaleStat = StatId.Mass,
            ContactAxisSign = 1f,
            CanInterruptTarget = true,
            SuperArmorStat = StatId.LungeSuperArmor,
            VictimHitstop = 0.072f,
            AttackerHitstop = 0.065f,
            KillHitstop = 0.095f,
            VictimShake = 5.8f,
            AttackerRecoilSpeed = 185f,
            WhiffCooldown = 0.62d
        },
        new AttackMoveDef
        {
            Id = "tail_swipe",
            ClipName = OpenOceanFish.TailSwipeClip,
            ImpactVfx = ImpactVfxKind.TailSwipe,
            PreferenceStat = StatId.TailSwipePreference,
            TriggerRangeStat = StatId.TailSwipeReach,
            TriggerMinDot = -1.01f,
            TriggerMaxDot = 0.25f,
            IsRearCounter = true,
            TrackTargetPitch = false,
            SurgeEndProgress = 0d,
            RecoveryMinSpeedMultiplier = 0.85f,
            VelocityLerpRate = 4f,
            ActiveStartProgress = 0.24d,
            ActiveEndProgress = 0.68d,
            HitMinDot = -1.01f,
            HitMaxDot = 0.45f,
            HitReachStat = StatId.TailSwipeReach,
            DamageStat = StatId.TailSwipeDamage,
            KnockbackBase = 580f,
            KnockbackScaleStat = StatId.TailKnockbackScale,
            ContactAxisSign = -1f,
            CanInterruptTarget = true,
            VictimHitstop = 0.060f,
            AttackerHitstop = 0.052f,
            KillHitstop = 0.095f,
            VictimShake = 4.8f,
            AttackerRecoilSpeed = 110f
        }
    ]);
}
