using Godot;
using SlimFramework.CutoutSkeletonDemo.Simulation;

namespace SlimFramework.CutoutSkeletonDemo;

/// <summary>特征变异标识。具体数值修饰统一定义在 <see cref="TraitCatalog"/>。</summary>
internal enum FishTrait
{
    None,
    /// <summary>利齿：撕咬伤害、下颌比例与撕咬倾向提高。</summary>
    RazorJaw,
    /// <summary>重角：体型厚度、质量、冲撞威力与冲刺霸体增强。</summary>
    ArmoredRam,
    /// <summary>鞭尾：尾鳍比例、尾击范围与尾击伤害增强。</summary>
    WhipTail,
    /// <summary>食腐：更远觅食嗅觉且满血也会主动抢食肉块。</summary>
    Scavenger
}

/// <summary>
/// 单条鱼的原始基因组：保存连续性状与变异标记，并通过 <see cref="BuildStatSheet"/> 生成统一属性表。
/// 纯数据，留在本样例里，不进插件。
/// </summary>
internal sealed class FishGenes
{
    /// <summary>基础斗性 [0..1]。&lt; 0.30 温和；&gt;= 0.72 极高斗性先手猎手。</summary>
    public float Aggression { get; init; }

    /// <summary>体型系数 [0.75..1.35]。影响血量、质量、碰撞半径与整体缩放。</summary>
    public float Size { get; init; }

    /// <summary>口部基因 [0.65..1.45]。影响头颌比例与撕咬能力。</summary>
    public float Mouth { get; init; }

    /// <summary>躯干基因 [0.65..1.45]。影响躯干厚度、耐力与冲撞能力。</summary>
    public float Body { get; init; }

    /// <summary>尾部基因 [0.65..1.45]。影响尾鳍尺寸、爆发倍率与尾击能力。</summary>
    public float Tail { get; init; }

    /// <summary>敏捷基因 [0.80..1.30]。影响游速、转向与鳍尺寸。</summary>
    public float Speed { get; init; }

    /// <summary>偏好的水层高度 [0.18..0.82]，0 靠近水面、1 靠近池底。</summary>
    public float PreferredDepth { get; init; } = 0.5f;

    public FishTrait Trait { get; init; }

    public const float ProactiveThreshold = 0.72f;

    public bool IsPassive => Aggression < 0.30f;

    public bool IsAggressive => Aggression >= ProactiveThreshold;

    public string TraitLabel => TraitCatalog.Default.Get(Trait).Label;

    public string TemperLabel => IsPassive ? "温和" : IsAggressive ? "好斗" : "均衡";

    /// <summary>由原始基因 + 特征数据表组装出该鱼的统一属性表。</summary>
    public StatSheet BuildStatSheet(TraitCatalog? traits = null)
    {
        var catalog = traits ?? TraitCatalog.Default;
        var sheet = new StatSheet();

        var bodyHalfLength = 38f * Size;
        var baseSpeed = (108f + (Speed * 42f)) / Mathf.Lerp(0.88f, 1.12f, (Size - 0.75f) / 0.60f);
        var minForward = Mathf.Max(55f, baseSpeed * 0.45f);
        var minTurnRadius = Mathf.Lerp(68f, 112f, (Size - 0.75f) / 0.60f)
            / Mathf.Lerp(0.88f, 1.15f, (Speed - 0.80f) / 0.50f);

        // --- 生理与运动 ---
        sheet.SetBase(StatId.MaxHp, Mathf.Round(36f + (Size * 28f) + (Body * 10f)), min: 1f);
        sheet.SetBase(StatId.Mass, Size * Size, min: 0.25f);
        sheet.SetBase(StatId.Radius, 22f * Size, min: 8f);
        sheet.SetBase(StatId.BodyHalfLength, bodyHalfLength, min: 14f);
        sheet.SetBase(StatId.BaseSpeed, baseSpeed, min: 30f);
        sheet.SetBase(StatId.DashSpeedScale, Speed, min: 0.45f);
        sheet.SetBase(StatId.MinForwardSpeed, minForward, min: 40f);
        sheet.SetBase(StatId.MinTurnRadius, minTurnRadius, min: 35f);
        sheet.SetBase(StatId.BurstSpeedMultiplier, 2.15f + (Tail * 0.32f) + ((Speed - 0.8f) * 0.55f), min: 2.2f, max: 3.05f);
        sheet.SetBase(StatId.BurstDuration, 0.34f + (Body * 0.14f), min: 0.38f, max: 0.58f);
        sheet.SetBase(StatId.BurstCost, 0.42f, min: 0.15f, max: 0.90f);
        sheet.SetBase(StatId.StaminaRegenRate, 0.25f + (Body * 0.10f), min: 0.10f);

        // --- 剪影形态 ---
        sheet.SetBase(StatId.UniformScale, CleanerFish.CombatScale * Size, min: 0.5f);
        sheet.SetBase(StatId.BodyThickness, 0.82f + ((Body - 0.70f) * 0.50f), min: 0.80f, max: 1.36f);
        sheet.SetBase(StatId.HeadScaleX, 0.90f + ((Mouth - 0.70f) * 0.30f), min: 0.88f, max: 1.24f);
        sheet.SetBase(StatId.JawScaleX, 0.84f + ((Mouth - 0.70f) * 0.62f), min: 0.82f, max: 1.50f);
        sheet.SetBase(StatId.JawScaleY, 0.88f + ((Mouth - 0.70f) * 0.45f), min: 0.85f, max: 1.42f);
        sheet.SetBase(StatId.TailScale, 0.76f + ((Tail - 0.70f) * 0.75f), min: 0.74f, max: 1.58f);
        sheet.SetBase(StatId.FinScale, 0.78f + ((Speed - 0.82f) * 0.95f), min: 0.76f, max: 1.38f);

        // --- 感官与行为 ---
        sheet.SetBase(StatId.Aggression, Aggression, min: 0f, max: 1f);
        sheet.SetBase(StatId.PreferredDepth, PreferredDepth, min: 0.15f, max: 0.85f);
        sheet.SetBase(StatId.ForageRange, 310f, min: 80f);
        sheet.SetBase(StatId.MeatSeekInjuryThreshold, 0.12f, min: -1f, max: 1f);
        sheet.SetBase(StatId.HoverAffinity, 1.0f, min: 0f);
        sheet.SetBase(StatId.ThreatAffinity, 1.0f, min: 0f);
        sheet.SetBase(StatId.HuntScoreBonus, 0f);

        // --- 战斗数值与招式偏好 ---
        sheet.SetBase(StatId.BiteDamage, 11f * Mouth, min: 1f);
        sheet.SetBase(StatId.BiteReach, bodyHalfLength + 16f, min: 20f);
        sheet.SetBase(StatId.BitePreference, Mouth * 1.15f, min: 0.05f);

        sheet.SetBase(StatId.LungeDamage, 9f * Body * Size, min: 1f);
        sheet.SetBase(StatId.LungeHitReach, bodyHalfLength + 20f, min: 20f);
        sheet.SetBase(StatId.LungeTriggerRange, bodyHalfLength + 115f, min: 40f);
        sheet.SetBase(StatId.LungePreference, Body * 1.0f, min: 0.05f);
        sheet.SetBase(StatId.LungeSuperArmor, 0f, min: 0f, max: 1f);

        sheet.SetBase(StatId.TailSwipeDamage, 8f * Tail, min: 1f);
        sheet.SetBase(StatId.TailSwipeReach, bodyHalfLength + 26f, min: 20f);
        sheet.SetBase(StatId.TailSwipePreference, Tail * 0.60f, min: 0.05f);
        sheet.SetBase(StatId.TailKnockbackScale, Tail, min: 0.3f);

        sheet.AddPermanentRange(catalog.Get(Trait).Modifiers);
        return sheet;
    }

    public static FishGenes CreateRandom(Random random, int index, TraitCatalog? traits = null)
    {
        var catalog = traits ?? TraitCatalog.Default;

        // 8 条鱼的斗性梯度：开局只有 2 条极高斗性（>= 0.72）会主动先手，其余温和/平和鱼随污染度上涨逐步被卷入
        var aggression = (index % 4) switch
        {
            0 => 0.76f + ((float)random.NextDouble() * 0.18f), // 极高斗性：开局先手制造第一滴血
            1 => 0.46f + ((float)random.NextDouble() * 0.16f), // 中等平和：轻度污染后加入混战
            2 => 0.30f + ((float)random.NextDouble() * 0.14f), // 偏温和：中高污染后躁动参战
            _ => 0.10f + ((float)random.NextDouble() * 0.14f)  // 温和型：开局绝不主动挑事，受击优先逃跑
        };

        return new FishGenes
        {
            Aggression = aggression,
            Size = 0.78f + ((float)random.NextDouble() * 0.52f),
            Mouth = 0.70f + ((float)random.NextDouble() * 0.75f),
            Body = 0.70f + ((float)random.NextDouble() * 0.75f),
            Tail = 0.70f + ((float)random.NextDouble() * 0.75f),
            Speed = 0.82f + ((float)random.NextDouble() * 0.46f),
            PreferredDepth = 0.20f + ((float)random.NextDouble() * 0.62f),
            Trait = catalog.RollRandom(random)
        };
    }
}
