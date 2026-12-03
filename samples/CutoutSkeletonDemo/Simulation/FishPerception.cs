using Godot;

namespace SlimFramework.CutoutSkeletonDemo.Simulation;

/// <summary>
/// 鱼的短期记忆与跨行为协作黑板（仇恨来源、逃逸安全点、冷却、悬停/威慑计时、目标锁定等）。
/// </summary>
internal sealed class FishBlackboard
{
    public CombatFish? Attacker { get; set; }

    public double AggroTimer { get; set; }

    public double AttackCooldown { get; set; }

    public double ThreatCooldown { get; set; }

    /// <summary>受击硬直结束当帧的瞬态反应信号（同帧消费并清零，绝不跨帧滞留）。</summary>
    public bool PendingRecoilReaction { get; set; }

    /// <summary>被强势对手威慑逼退当帧的瞬态信号（同帧消费并清零）。</summary>
    public bool PendingThreatYield { get; set; }

    public CombatFish? CommittedHuntTarget { get; set; }

    public CombatFish? RetaliationTarget { get; set; }

    public CombatFish? ThreatTarget { get; set; }

    public double ThreatTimer { get; set; }

    /// <summary>对同一威慑候选者只掷一次“是否先威慑示威”的骰子。</summary>
    public CombatFish? LastThreatRolledCandidate { get; set; }

    public bool WantsThreatForCandidate { get; set; }

    public MeatChunk? MeatTarget { get; set; }

    public double FleeTimer { get; set; }

    /// <summary>威慑退让后的短暂护航期：期间不会被路过肉块立刻打断退让。</summary>
    public double ThreatYieldGraceTimer { get; set; }

    public Vector2 FleeSafePoint { get; set; }

    public double HoverTimer { get; set; }

    public bool HoverRequested { get; set; }

    public double DisengageTimer { get; set; }

    public Vector2 DisengagePoint { get; set; }

    public Vector2 WanderPoint { get; set; }

    public double WanderTimer { get; set; }

    public float BreathPhase { get; set; }

    public void TickTimers(double dt)
    {
        BreathPhase += (float)dt * 2.6f;

        if (AggroTimer > 0d)
        {
            AggroTimer -= dt;
            if (AggroTimer <= 0d)
                Attacker = null;
        }

        if (AttackCooldown > 0d)
            AttackCooldown = Math.Max(0d, AttackCooldown - dt);

        if (ThreatCooldown > 0d)
            ThreatCooldown = Math.Max(0d, ThreatCooldown - dt);

        if (ThreatYieldGraceTimer > 0d)
            ThreatYieldGraceTimer = Math.Max(0d, ThreatYieldGraceTimer - dt);
    }

    public void ClearCompetingForThreatYield()
    {
        PendingRecoilReaction = false;
        CommittedHuntTarget = null;
        RetaliationTarget = null;
        ThreatTarget = null;
        ThreatTimer = 0d;
        MeatTarget = null;
        HoverTimer = 0d;
        HoverRequested = false;
        DisengageTimer = 0d;
    }

    public void ClearOnKnockout()
    {
        Attacker = null;
        AggroTimer = 0d;
        PendingRecoilReaction = false;
        PendingThreatYield = false;
        CommittedHuntTarget = null;
        RetaliationTarget = null;
        ThreatTarget = null;
        ThreatTimer = 0d;
        LastThreatRolledCandidate = null;
        WantsThreatForCandidate = false;
        MeatTarget = null;
        FleeTimer = 0d;
        ThreatYieldGraceTimer = 0d;
        HoverTimer = 0d;
        HoverRequested = false;
        DisengageTimer = 0d;
    }
}

/// <summary>单帧生物感官快照：视觉锥、侧线水流、血腥/肉块气味羽流、猎物与独立威慑候选、群游力与墙角判定。</summary>
internal sealed class FishSenseSnapshot
{
    public float LocalBloodArousal { get; set; }

    public bool HasMeatScent { get; set; }

    public CombatFish? LateralThreat { get; set; }

    public MeatChunk? NearestMeat { get; set; }

    public CombatFish? BestPrey { get; set; }

    public float BestPreyDistance { get; set; }

    /// <summary>独立于偏好伤鱼的 BestPrey，专门筛选视野内健康、体型相近的可见威慑对手。</summary>
    public CombatFish? ThreatCandidate { get; set; }

    public Vector2 SchoolingForce { get; set; }

    public bool IsCornered { get; set; }
}

/// <summary>
/// 生物感官感知器：按 250° 视野锥 + 后方盲区、侧线水流、血腥/肉块扩散羽流刷新 <see cref="FishSenseSnapshot"/>，
/// 同时把伤势减速与局部血腥躁动同步到属性表的动态修饰层。
/// </summary>
internal sealed class FishPerception
{
    public const string DynamicInjurySource = "state:injury";
    public const string DynamicBloodSource = "env:blood_arousal";

    public FishSenseSnapshot Snapshot { get; } = new();

    public void SyncDynamicStats(CombatFish self, FishArena arena, TankRules rules)
    {
        var localArousal = arena.SampleBloodArousalAt(self.Position);
        Snapshot.LocalBloodArousal = localArousal;

        var injuryScale = 1f - (rules.InjurySpeedPenalty * self.InjuryRatio);
        self.Stats.SetDynamic(DynamicInjurySource, StatId.BaseSpeed, StatModOp.Multiply, injuryScale);
        self.Stats.SetDynamic(DynamicInjurySource, StatId.DashSpeedScale, StatModOp.Multiply, injuryScale);

        self.Stats.SetDynamic(
            DynamicBloodSource,
            StatId.Aggression,
            StatModOp.Add,
            localArousal * rules.PollutionAggressionGain);
    }

    public void Refresh(CombatFish self, FishArena arena, TankRules rules)
    {
        SyncDynamicStats(self, arena, rules);

        var pos = self.Position;
        var forward = Vector2.Right.Rotated(self.Heading);
        var baseAggression = self.Stats.GetStatic(StatId.Aggression);
        var effectiveAggression = self.Stats.Get(StatId.Aggression);

        // 先清理已死亡或脱战的锁定追击目标，防止残留引用挡住新目标的威慑示威
        if (self.Blackboard.CommittedHuntTarget is { } committed)
        {
            var maxChase = Mathf.Max(rules.ComputeAcquireRange(effectiveAggression) * 1.4f, 340f);
            if (!committed.Alive || pos.DistanceTo(committed.Position) > maxChase)
                self.Blackboard.CommittedHuntTarget = null;
        }

        Snapshot.HasMeatScent = arena.HasMeatScentAt(pos);
        Snapshot.LateralThreat = FindLateralLineThreat(self, arena, rules, baseAggression);
        Snapshot.NearestMeat = FindPerceivedMeat(self, pos, forward, arena, rules);
        (Snapshot.BestPrey, Snapshot.BestPreyDistance) = FindBestPrey(self, pos, forward, arena, rules, effectiveAggression);
        Snapshot.ThreatCandidate = FindThreatCandidate(self, pos, forward, arena, rules, effectiveAggression);
        Snapshot.SchoolingForce = baseAggression < 0.48f ? ComputeSchoolingForce(self, pos, arena, rules) : Vector2.Zero;
        Snapshot.IsCornered = ComputeIsCornered(self, pos, arena);

        // 对同一新威慑候选者只掷一次骰子
        if (!ReferenceEquals(Snapshot.ThreatCandidate, self.Blackboard.LastThreatRolledCandidate))
        {
            self.Blackboard.LastThreatRolledCandidate = Snapshot.ThreatCandidate;
            if (Snapshot.ThreatCandidate != null)
            {
                var chance = Mathf.Clamp(0.45f * self.Stats.Get(StatId.ThreatAffinity), 0f, 0.90f);
                self.Blackboard.WantsThreatForCandidate = arena.NextDouble() < chance;
            }
            else
            {
                self.Blackboard.WantsThreatForCandidate = false;
            }
        }
    }

    public static bool CanSee(Vector2 origin, Vector2 forward, Vector2 targetPos, float range, TankRules rules)
    {
        var delta = targetPos - origin;
        var distSq = delta.LengthSquared();
        if (distSq > range * range)
            return false;
        if (distSq < 1f)
            return true;
        return forward.Dot(delta / Mathf.Sqrt(distSq)) >= rules.VisionHalfAngleCos;
    }

    public static bool HasMeatCompetitor(CombatFish self, FishArena arena, Vector2 meatPos)
    {
        foreach (var other in arena.Fish)
        {
            if (!other.Alive || ReferenceEquals(other, self))
                continue;
            if (other.Position.DistanceSquaredTo(meatPos) < 190f * 190f)
                return true;
        }

        return false;
    }

    public static Vector2 PickSafeSpot(CombatFish self, FishArena arena)
    {
        var bestPoint = arena.RandomPoint();
        var bestScore = float.NegativeInfinity;
        var bounds = arena.Bounds;
        var center = bounds.GetCenter();
        var attacker = self.Blackboard.Attacker;
        var selfScale = self.Stats.Get(StatId.UniformScale);

        for (var i = 0; i < 8; i++)
        {
            var angle = (i * Mathf.Tau / 8f) + ((float)arena.NextDouble() * 0.30f);
            var dist = 250f + ((float)arena.NextDouble() * 140f);
            var rawOffset = new Vector2(Mathf.Cos(angle) * dist, Mathf.Sin(angle) * dist * 0.60f);
            var candidate = arena.Clamp(self.Position + rawOffset);

            var score = 0f;
            if (attacker != null && attacker.Alive)
                score += candidate.DistanceTo(attacker.Position) * 1.4f;

            foreach (var other in arena.Fish)
            {
                if (!other.Alive || ReferenceEquals(other, self) || ReferenceEquals(other, attacker))
                    continue;
                if (!other.IsInnateAggressive(arena.Rules) && other.Stats.Get(StatId.UniformScale) <= selfScale)
                    continue;
                var d = candidate.DistanceTo(other.Position);
                if (d < 180f)
                    score -= (180f - d) * 0.85f;
            }

            var wallClearance = Mathf.Min(
                Mathf.Min(candidate.X - bounds.Position.X, bounds.End.X - candidate.X),
                Mathf.Min(candidate.Y - bounds.Position.Y, bounds.End.Y - candidate.Y));
            score += Mathf.Min(wallClearance, 140f) * 0.75f;
            score -= candidate.DistanceTo(center) * 0.12f;

            if (self.InjuryRatio > 0.15f)
            {
                var meat = arena.FindNearestMeat(candidate, 130f);
                if (meat != null)
                    score += 110f;
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestPoint = candidate;
            }
        }

        return bestPoint;
    }

    public static Vector2 PickWanderPoint(CombatFish self, FishArena arena)
    {
        var bounds = arena.Bounds;
        var minX = bounds.Position.X + 95f;
        var maxX = bounds.End.X - 95f;
        var minY = bounds.Position.Y + 72f;
        var maxY = bounds.End.Y - 72f;

        var dirX = self.Locomotion.FacingSign;
        if ((dirX > 0 && self.Position.X > maxX - 150f) || (dirX < 0 && self.Position.X < minX + 150f))
            dirX = -dirX;
        else if (arena.NextDouble() < 0.04)
            dirX = -dirX;

        var stepX = dirX * (340f + ((float)arena.NextDouble() * 340f));
        var preferredY = Mathf.Lerp(minY, maxY, self.Stats.Get(StatId.PreferredDepth));
        var dySpan = arena.NextDouble() < 0.14 ? 175f : 70f;
        var randomY = self.Position.Y + (((float)(arena.NextDouble() * 2.0) - 1.0f) * dySpan);
        var targetY = Mathf.Lerp(randomY, preferredY, 0.38f);

        return new Vector2(
            Mathf.Clamp(self.Position.X + stepX, minX, maxX),
            Mathf.Clamp(targetY, minY, maxY));
    }

    private static CombatFish? FindLateralLineThreat(CombatFish self, FishArena arena, TankRules rules, float baseAggression)
    {
        var rangeSq = rules.LateralLineRange * rules.LateralLineRange;
        var selfScale = self.Stats.Get(StatId.UniformScale);
        foreach (var other in arena.Fish)
        {
            if (!other.Alive || ReferenceEquals(other, self))
                continue;
            var distSq = self.Position.DistanceSquaredTo(other.Position);
            if (distSq > rangeSq)
                continue;
            var fastThreat = other.IsBursting
                || other.CurrentForwardSpeed > rules.LateralLineFastSpeed
                || other.DealsDamage;
            if (!fastThreat)
                continue;
            if (baseAggression < 0.55f || other.Stats.Get(StatId.UniformScale) > selfScale + (0.12f * CleanerFish.CombatScale))
                return other;
        }

        return null;
    }

    private MeatChunk? FindPerceivedMeat(CombatFish self, Vector2 pos, Vector2 forward, FishArena arena, TankRules rules)
    {
        var forageRange = self.Stats.Get(StatId.ForageRange);
        var meat = arena.FindNearestMeat(pos, forageRange);
        if (meat == null)
            return null;
        if (!CanSee(pos, forward, meat.Position, forageRange, rules) && !Snapshot.HasMeatScent)
            return null;
        return meat;
    }

    private (CombatFish? Prey, float Distance) FindBestPrey(
        CombatFish self,
        Vector2 pos,
        Vector2 forward,
        FishArena arena,
        TankRules rules,
        float effectiveAggression)
    {
        var range = rules.ComputeAcquireRange(effectiveAggression);
        if (range <= 0f)
            return (null, float.PositiveInfinity);

        CombatFish? chosen = null;
        var bestScore = float.NegativeInfinity;
        var bestDist = float.PositiveInfinity;
        var rangeSq = range * range;
        var localArousal = Snapshot.LocalBloodArousal;
        var innateAggressive = self.IsInnateAggressive(rules);
        var selfSize = self.Stats.Get(StatId.UniformScale) / CleanerFish.CombatScale;

        foreach (var other in arena.Fish)
        {
            if (!other.Alive || ReferenceEquals(other, self))
                continue;
            var distSq = pos.DistanceSquaredTo(other.Position);
            if (distSq > rangeSq)
                continue;

            var visible = CanSee(pos, forward, other.Position, range, rules);
            var smelledBlood = other.InjuryRatio > 0.08f && localArousal > 0.10f;
            if (!visible && !smelledBlood)
                continue;

            var dist = Mathf.Sqrt(distSq);
            var otherSize = other.Stats.Get(StatId.UniformScale) / CleanerFish.CombatScale;
            var bloodBonus = other.InjuryRatio * (260f + (localArousal * 340f));
            var sizeBonus = (selfSize - otherSize) * (innateAggressive ? 40f : 110f);
            var score = -dist + bloodBonus + sizeBonus;
            if (score > bestScore)
            {
                bestScore = score;
                bestDist = dist;
                chosen = other;
            }
        }

        if (chosen == null)
            return (null, float.PositiveInfinity);

        // 原本平和、受血腥刺激才躁动的鱼在低污染时优先只挑受伤目标
        if (!innateAggressive && chosen.InjuryRatio < 0.08f && localArousal < 0.45f && effectiveAggression < 0.85f)
            return (null, float.PositiveInfinity);

        return (chosen, bestDist);
    }

    /// <summary>
    /// 独立筛选健康且体型接近的可见威慑对手：避免被优先挑伤鱼的 BestPrey 彻底遮蔽，
    /// 同时严格遵守 ProactiveAggressionThreshold，绝不破坏干净水域低斗性不先手的不变量。
    /// </summary>
    private CombatFish? FindThreatCandidate(
        CombatFish self,
        Vector2 pos,
        Vector2 forward,
        FishArena arena,
        TankRules rules,
        float effectiveAggression)
    {
        if (Snapshot.LocalBloodArousal >= rules.ThreatMaxArousal)
            return null;
        var range = Mathf.Min(rules.ComputeAcquireRange(effectiveAggression), rules.ThreatMaxDistance);
        if (range <= rules.ThreatMinDistance)
            return null;

        CombatFish? best = null;
        var bestDistSq = float.MaxValue;
        var minSq = rules.ThreatMinDistance * rules.ThreatMinDistance;
        var maxSq = range * range;
        var selfSize = self.Stats.Get(StatId.UniformScale) / CleanerFish.CombatScale;

        foreach (var other in arena.Fish)
        {
            if (!other.Alive || ReferenceEquals(other, self) || other.InjuryRatio >= rules.ThreatMaxInjury)
                continue;
            var otherSize = other.Stats.Get(StatId.UniformScale) / CleanerFish.CombatScale;
            if (Mathf.Abs(selfSize - otherSize) >= rules.ThreatSizeTolerance)
                continue;
            var distSq = pos.DistanceSquaredTo(other.Position);
            if (distSq <= minSq || distSq > maxSq)
                continue;
            if (!CanSee(pos, forward, other.Position, range, rules))
                continue;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = other;
            }
        }

        return best;
    }

    private static Vector2 ComputeSchoolingForce(CombatFish self, Vector2 pos, FishArena arena, TankRules rules)
    {
        var align = Vector2.Zero;
        var cohere = Vector2.Zero;
        var count = 0;
        var maxSq = rules.SchoolingRange * rules.SchoolingRange;
        var minSq = rules.SchoolingMinDist * rules.SchoolingMinDist;
        foreach (var other in arena.Fish)
        {
            if (!other.Alive || ReferenceEquals(other, self) || other.IsInnateAggressive(rules))
                continue;
            var distSq = pos.DistanceSquaredTo(other.Position);
            if (distSq > maxSq || distSq < minSq)
                continue;
            align += Vector2.Right.Rotated(other.Heading);
            cohere += (other.Position - pos) / Mathf.Sqrt(distSq);
            count++;
        }

        if (count == 0)
            return Vector2.Zero;
        return ((align / count) * 0.7f) + ((cohere / count) * 0.3f);
    }

    private static bool ComputeIsCornered(CombatFish self, Vector2 pos, FishArena arena)
    {
        var attacker = self.Blackboard.Attacker;
        if (attacker == null || !attacker.Alive)
            return false;
        if (pos.DistanceSquaredTo(attacker.Position) >= 95f * 95f)
            return false;
        var min = arena.Bounds.Position;
        var max = arena.Bounds.End;
        var nearEdge = pos.X < min.X + 95f || pos.X > max.X - 95f
            || pos.Y < min.Y + 85f || pos.Y > max.Y - 85f;
        return nearEdge || self.Locomotion.Stamina < 0.18f;
    }
}
