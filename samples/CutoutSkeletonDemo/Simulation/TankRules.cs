namespace SlimFramework.CutoutSkeletonDemo.Simulation;

/// <summary>
/// 鱼缸生态与对战的集中规则参数表。
/// 所有环境、物理、血腥污染、气味羽流、肉块与俯仰/转身约束都从这里读取，避免常量散落在行为分支中。
/// </summary>
internal sealed class TankRules
{
    public static TankRules CreateDefault() => new();

    // --- 族群与碰撞 ---
    public int FishCount { get; set; } = 8;

    public int CollisionIterations { get; set; } = 2;

    public float CollisionPushFactor { get; set; } = 0.85f;

    public float SoftSeparationScale { get; set; } = 1.65f;

    public float SoftSeparationStrength { get; set; } = 3.8f;

    public float WallEdgeMargin { get; set; } = 132f;

    public float WallPushStrength { get; set; } = 320f;

    // --- 血腥污染、气味羽流与肉块 ---
    public bool PollutionEnabled { get; set; } = true;

    /// <summary>主动挑衅门槛：低污染时只有极高斗性（>= 0.72）的鱼会先手。</summary>
    public float ProactiveAggressionThreshold { get; set; } = 0.72f;

    /// <summary>温和鱼判定上限（&lt; 0.30）：低污染绝不主动挑事，受击默认爆发逃逸。</summary>
    public float PassiveAggressionCeiling { get; set; } = 0.30f;

    /// <summary>局部血腥浓度对即时斗性的最大推高量。</summary>
    public float PollutionAggressionGain { get; set; } = 0.55f;

    /// <summary>满伤势时的游速/冲刺速度惩罚比例。</summary>
    public float InjurySpeedPenalty { get; set; } = 0.28f;

    public float HitPollutionPerDamage { get; set; } = 0.0085f;

    public float HitScentPerDamage { get; set; } = 0.04f;

    public float DeathPollutionGain { get; set; } = 0.16f;

    public float MeatPollutionPerSecond { get; set; } = 0.008f;

    public float WoundedPollutionPerSecond { get; set; } = 0.014f;

    public float NaturalFilterPerSecond { get; set; } = 0.010f;

    public float MeatEatPollutionRelief { get; set; } = 0.03f;

    public float LocalScentWeight { get; set; } = 0.78f;

    public float GlobalPollutionBackgroundWeight { get; set; } = 0.35f;

    public float BloodScentMaxRadius { get; set; } = 560f;

    public float BloodScentLifetime { get; set; } = 8.5f;

    public float MeatScentMaxRadius { get; set; } = 540f;

    public float MeatScentLifetime { get; set; } = 14f;

    public float MeatHealTotalRatio { get; set; } = 0.42f;

    // --- 侧视游动与俯仰/转身约束 ---
    /// <summary>全局安全俯仰上限（约 ±44.7°），确保绝不出现竖直上下游。</summary>
    public float GlobalMaxPitchRad { get; set; } = 0.78f;

    public float WanderMaxPitchRad { get; set; } = 0.31f;

    public float HoverPitchLevelRate { get; set; } = 0.80f;

    public float ThreatMaxPitchRad { get; set; } = 0.25f;

    public float ApproachFarMaxPitchRad { get; set; } = 0.52f;

    public float ApproachCloseMaxPitchRad { get; set; } = 0.73f;

    public float FleeMaxPitchRad { get; set; } = 0.49f;

    public float ForageFarMaxPitchRad { get; set; } = 0.56f;

    public float ForageCloseMaxPitchRad { get; set; } = 0.77f;

    public float DisengageMaxPitchRad { get; set; } = 0.38f;

    public float WanderFlipCooldown { get; set; } = 1.50f;

    public float CombatFlipCooldown { get; set; } = 0.95f;

    public float FleeFlipCooldown { get; set; } = 0.70f;

    public float ThreatFlipCooldown { get; set; } = 0.85f;

    public float ForageFlipCooldown { get; set; } = 0.90f;

    public float DisengageFlipCooldown { get; set; } = 0.90f;

    public float YawFlipDotThreshold { get; set; } = -0.52f;

    public float YawTurnRateNormal { get; set; } = 5.2f;

    public float YawTurnRateBurst { get; set; } = 7.2f;

    public float ShoveDuration { get; set; } = 0.18f;

    // --- 感官与威慑节奏 ---
    /// <summary>约 250° 双侧视野锥（±125°，cos(125°) ≈ -0.57），保留正后方盲区。</summary>
    public float VisionHalfAngleCos { get; set; } = -0.57f;

    public float LateralLineRange { get; set; } = 128f;

    public float LateralLineFastSpeed { get; set; } = 158f;

    public float SchoolingRange { get; set; } = 230f;

    public float SchoolingMinDist { get; set; } = 68f;

    public double AggroMemorySeconds { get; set; } = 4.0d;

    public float ThreatIntimidationMargin { get; set; } = 0.28f;

    public float ThreatSizeTolerance { get; set; } = 0.30f;

    public float ThreatMaxInjury { get; set; } = 0.15f;

    public float ThreatMaxArousal { get; set; } = 0.65f;

    public float ThreatMinDistance { get; set; } = 95f;

    public float ThreatMaxDistance { get; set; } = 340f;

    public double ThreatYieldCooldown { get; set; } = 1.1d;

    public double ThreatCooldownSeconds { get; set; } = 3.5d;

    public float ComputeAcquireRange(float effectiveAggression)
    {
        if (effectiveAggression < ProactiveAggressionThreshold)
            return 0f;
        var t = (effectiveAggression - ProactiveAggressionThreshold)
            / MathF.Max(1f - ProactiveAggressionThreshold, 0.001f);
        return float.Lerp(270f, 440f, Math.Clamp(t, 0f, 1f));
    }
}
