using Godot;

namespace SlimFramework.CutoutSkeletonDemo.Simulation;

/// <summary>
/// 默认鱼类行为集合工厂与 8 个独立效用行为实现。
/// 约束：所有 <see cref="IFishBehavior.Evaluate"/> 均严格纯只读无副作用；
/// 任何行为在当前运行目标失效时绝不借“新入口分支”续命导致跳过 OnEnter，消除定身死锁。
/// </summary>
internal static class FishBehaviorSet
{
    public static IReadOnlyList<IFishBehavior> CreateDefault() =>
    [
        new WanderBehavior(),
        new HoverBehavior(),
        new ThreatDisplayBehavior(),
        new HuntBehavior(),
        new RetaliateBehavior(),
        new FleeBehavior(),
        new ForageBehavior(),
        new DisengageBehavior()
    ];

    internal static bool ShouldFleeAfterHit(FishBrainContext ctx)
    {
        var self = ctx.Self;
        var attacker = ctx.Memory.Attacker;
        if (attacker == null || !attacker.Alive)
            return false;

        if (self.IsInnatePassive(ctx.Rules))
            return !ctx.Sense.IsCornered;

        var baseAggression = self.Stats.GetStatic(StatId.Aggression);
        if (self.IsInnateAggressive(ctx.Rules))
            return self.InjuryRatio > 0.78f && baseAggression < 0.80f;

        var selfSize = self.Stats.Get(StatId.UniformScale) / CleanerFish.CombatScale;
        var attackerSize = attacker.Stats.Get(StatId.UniformScale) / CleanerFish.CombatScale;
        return self.InjuryRatio > 0.45f || attackerSize > selfSize + 0.16f;
    }

    internal static bool IsCorneredReversalReady(FishBrainContext ctx)
    {
        if (ctx.Self.CurrentBehavior != BehaviorKind.Flee)
            return false;
        var attacker = ctx.Memory.Attacker;
        return attacker != null
            && attacker.Alive
            && !ctx.Locomotion.IsBursting
            && ctx.Sense.IsCornered
            && ctx.Self.Position.DistanceSquaredTo(attacker.Position) < 70f * 70f;
    }

    internal static void StepChase(
        FishBrainContext ctx,
        CombatFish target,
        double dt,
        bool isRetaliation)
    {
        var self = ctx.Self;
        var to = target.Position - self.Position;
        var dist = to.Length();
        var forward = Vector2.Right.Rotated(self.Heading);
        var facingDot = dist > 1f ? forward.Dot(to / dist) : 1f;

        var chosenMove = ctx.Attack.TrySelectStrikeMove(self, target, dist, facingDot);
        if (chosenMove != null)
        {
            self.BeginStrike(ctx.Arena, chosenMove, target, isRetaliation);
            return;
        }

        // 进入中近距离且对准猎物时触发扑击爆发，迅速切入攻击范围
        var triggerBoostDist = ctx.Stats.Get(StatId.LungeTriggerRange) + 130f;
        var biteGap = ctx.Stats.Get(StatId.BiteReach) + target.Stats.Get(StatId.Radius);
        if (dist <= triggerBoostDist && dist > biteGap && facingDot >= 0.50f)
            ctx.Locomotion.TryStartBurst(durationScale: 0.9f, emergency: false, ctx.Stats, ctx.Arena);

        var dir = dist > 1f ? to / dist : forward;
        var speed = ctx.Stats.Get(StatId.BaseSpeed);
        var targetSpeed = ctx.Locomotion.IsBursting
            ? speed * ctx.Stats.Get(StatId.BurstSpeedMultiplier)
            : speed * (isRetaliation ? 0.98f : 0.92f);
        var maxPitch = dist > 160f ? ctx.Rules.ApproachFarMaxPitchRad : ctx.Rules.ApproachCloseMaxPitchRad;

        ctx.Locomotion.SteerSideView(
            dir,
            targetSpeed,
            (float)dt,
            ctx.Arena,
            self,
            ctx.Stats,
            ctx.Rules,
            maxPitch,
            ctx.Rules.CombatFlipCooldown);
    }
}

/// <summary>常态巡游与松散群游：沿偏好水层横跨大半鱼缸，段落结束可自然过渡到悬停。</summary>
internal sealed class WanderBehavior : IFishBehavior
{
    public BehaviorKind Kind => BehaviorKind.Wander;

    public float MinCommitSeconds => 0.25f;

    public float InertiaBonus => 2f;

    public float Evaluate(FishBrainContext ctx) => 20f;

    public void OnEnter(FishBrainContext ctx)
    {
        ctx.Memory.HoverRequested = false;
        if (ctx.Memory.WanderTimer <= 0.30d || ctx.Self.Position.DistanceSquaredTo(ctx.Memory.WanderPoint) < 52f * 52f)
        {
            ctx.Memory.WanderPoint = FishPerception.PickWanderPoint(ctx.Self, ctx.Arena);
            ctx.Memory.WanderTimer = 2.4d + (ctx.Arena.NextDouble() * 2.2d);
        }
    }

    public void Tick(FishBrainContext ctx, double dt)
    {
        var memory = ctx.Memory;
        memory.WanderTimer -= dt;
        if (memory.WanderTimer <= 0d || ctx.Self.Position.DistanceSquaredTo(memory.WanderPoint) < 52f * 52f)
        {
            var baseHoverChance = ctx.Sense.LocalBloodArousal < 0.25f ? 0.50f : 0.24f;
            var hoverChance = Mathf.Clamp(baseHoverChance * ctx.Stats.Get(StatId.HoverAffinity), 0f, 0.85f);
            if (memory.AttackCooldown <= 0d && ctx.Arena.NextDouble() < hoverChance)
                memory.HoverRequested = true;

            // 无论是否切往悬停都同步刷新下一个巡游目标点，保证当帧不僵直停步
            memory.WanderPoint = FishPerception.PickWanderPoint(ctx.Self, ctx.Arena);
            memory.WanderTimer = 2.6d + (ctx.Arena.NextDouble() * 2.4d);
        }

        var to = memory.WanderPoint - ctx.Self.Position;
        var desiredDir = to.LengthSquared() < 4f ? Vector2.Right.Rotated(ctx.Self.Heading) : to.Normalized();

        if (ctx.Sense.SchoolingForce.LengthSquared() > 0.001f)
            desiredDir = (desiredDir + (ctx.Sense.SchoolingForce * 0.45f)).Normalized();

        var coastWave = 0.5f + (0.5f * Mathf.Sin(ctx.Locomotion.CoastPhase));
        var cruiseSpeed = ctx.Stats.Get(StatId.BaseSpeed) * (0.38f + (0.24f * coastWave));
        ctx.Locomotion.SteerSideView(
            desiredDir,
            cruiseSpeed,
            (float)dt,
            ctx.Arena,
            ctx.Self,
            ctx.Stats,
            ctx.Rules,
            ctx.Rules.WanderMaxPitchRad,
            ctx.Rules.WanderFlipCooldown);
    }

    public void OnExit(FishBrainContext ctx) { }
}

/// <summary>悬停静漂与鳃呼吸：锁死朝向柔和刹停、随暗流轻沉浮，感应到威胁/肉块/猎物立刻退出。</summary>
internal sealed class HoverBehavior : IFishBehavior
{
    public BehaviorKind Kind => BehaviorKind.Hover;

    public float MinCommitSeconds => 0.35f;

    public float InertiaBonus => 3f;

    public float Evaluate(FishBrainContext ctx)
    {
        if (ctx.Self.CurrentBehavior == BehaviorKind.Hover)
            return ctx.Memory.HoverTimer > 0d ? 32f : 0f;

        // 仅允许从常态游荡自然过渡到悬停，且分数高于 Wander 紧急切换门槛，避免 MinCommit 僵直
        return ctx.Self.CurrentBehavior == BehaviorKind.Wander
            && ctx.Memory.HoverRequested
            && ctx.Memory.AttackCooldown <= 0d
            ? 40f
            : 0f;
    }

    public void OnEnter(FishBrainContext ctx)
    {
        ctx.Memory.HoverRequested = false;
        ctx.Memory.HoverTimer = 1.4d + (ctx.Arena.NextDouble() * 1.8d);
        ctx.Self.RecordHoverStart();
    }

    public void Tick(FishBrainContext ctx, double dt)
    {
        ctx.Memory.HoverTimer -= dt;
        var current = ctx.Arena.WaterCurrentAt(ctx.Self.Position);
        ctx.Locomotion.StepHover((float)dt, current, ctx.Memory.BreathPhase, ctx.Arena, ctx.Rules);

        var jawAngle = 0.02f + (0.06f * (0.5f + (0.5f * Mathf.Sin(ctx.Memory.BreathPhase * 1.8f))));
        ctx.Presenter.SetJawOverride(jawAngle);

        if (ctx.Memory.HoverTimer <= 0d)
        {
            ctx.Memory.WanderPoint = FishPerception.PickWanderPoint(ctx.Self, ctx.Arena);
            ctx.Memory.WanderTimer = 2.6d + (ctx.Arena.NextDouble() * 2.2d);
        }
    }

    public void OnExit(FishBrainContext ctx)
    {
        ctx.Memory.HoverTimer = 0d;
        ctx.Memory.HoverRequested = false;
        ctx.Presenter.ClearJawOverride();
        if (ctx.Locomotion.ForwardSpeed < ctx.Stats.Get(StatId.MinForwardSpeed) * 0.5f)
            ctx.Locomotion.SetCruiseResumeSpeed(ctx.Stats);
    }
}

/// <summary>开打前的威慑炫耀：双方侧身量体型、张嘴尾震；明显弱势一方收鳍退让，势均力敌则扑击开战。</summary>
internal sealed class ThreatDisplayBehavior : IFishBehavior
{
    public BehaviorKind Kind => BehaviorKind.ThreatDisplay;

    public float MinCommitSeconds => 0.40f;

    public float InertiaBonus => 4f;

    public float Evaluate(FishBrainContext ctx)
    {
        var memory = ctx.Memory;

        // 处于威慑态时仅检验当前锁定的 ThreatTarget；目标死亡/跑远/计时结束一律归零触发完整退出
        if (ctx.Self.CurrentBehavior == BehaviorKind.ThreatDisplay)
        {
            return memory.ThreatTimer > 0d
                && memory.ThreatTarget is { Alive: true } active
                && ctx.Self.Position.DistanceTo(active.Position) <= ctx.Rules.ThreatMaxDistance
                ? 78f
                : 0f;
        }

        if (memory.AttackCooldown > 0d
            || memory.ThreatCooldown > 0d
            || memory.CommittedHuntTarget != null
            || !memory.WantsThreatForCandidate)
            return 0f;

        var candidate = ctx.Sense.ThreatCandidate;
        return candidate != null && candidate.Alive ? 76f : 0f;
    }

    public void OnEnter(FishBrainContext ctx)
    {
        ctx.Memory.ThreatTarget = ctx.Sense.ThreatCandidate;
        ctx.Memory.ThreatTimer = 0.75d + (ctx.Arena.NextDouble() * 0.35d);
        ctx.Self.RecordThreatDisplayStart();
    }

    public void Tick(FishBrainContext ctx, double dt)
    {
        var memory = ctx.Memory;
        var target = memory.ThreatTarget;
        if (target == null || !target.Alive)
        {
            memory.ThreatTimer = 0d;
            return;
        }

        memory.ThreatTimer -= dt;
        var to = target.Position - ctx.Self.Position;
        var dist = to.Length();
        if (dist > ctx.Rules.ThreatMaxDistance)
        {
            memory.ThreatTimer = 0d;
            return;
        }

        ctx.Presenter.SetJawOverride(0.16f + (0.06f * Mathf.Sin(memory.BreathPhase * 4.5f)));

        var dir = dist > 110f
            ? to / Mathf.Max(dist, 1f)
            : new Vector2(Mathf.Sign(to.X == 0f ? ctx.Locomotion.FacingSign : to.X), 0f);
        ctx.Locomotion.SteerSideView(
            dir,
            ctx.Stats.Get(StatId.BaseSpeed) * 0.58f,
            (float)dt,
            ctx.Arena,
            ctx.Self,
            ctx.Stats,
            ctx.Rules,
            ctx.Rules.ThreatMaxPitchRad,
            ctx.Rules.ThreatFlipCooldown);

        if (memory.ThreatTimer > 0d)
            return;

        // 威慑结算
        var myPower = ctx.Self.IntimidationScore(ctx.Sense.LocalBloodArousal, ctx.Rules);
        var rivalPower = target.IntimidationScore(ctx.Arena.SampleBloodArousalAt(target.Position), ctx.Rules);
        memory.WantsThreatForCandidate = false;
        memory.ThreatCooldown = ctx.Rules.ThreatCooldownSeconds;

        if (rivalPower < myPower - ctx.Rules.ThreatIntimidationMargin
            && !target.IsInnateAggressive(ctx.Rules)
            && !target.IsAttacking)
        {
            target.YieldToThreat(ctx.Self, ctx.Arena);
            ctx.Self.RecordThreatYield();
            memory.AttackCooldown = Math.Max(memory.AttackCooldown, ctx.Rules.ThreatYieldCooldown);
            memory.ThreatTarget = null;
            return;
        }

        // 势均力敌：爆发扑击正式开战
        memory.CommittedHuntTarget = target;
        ctx.Attack.PlanApproachMove(ctx.Stats, ctx.Arena.Random);
        ctx.Locomotion.TryStartBurst(durationScale: 0.85f, emergency: false, ctx.Stats, ctx.Arena);
        memory.ThreatTarget = null;
    }

    public void OnExit(FishBrainContext ctx)
    {
        ctx.Presenter.ClearJawOverride();
        ctx.Memory.ThreatTimer = 0d;
        ctx.Memory.ThreatTarget = null;
        ctx.Memory.WantsThreatForCandidate = false;
    }
}

/// <summary>主动索敌与扑击：高斗性或血腥躁动鱼追击锁定猎物并择机施放招式。</summary>
internal sealed class HuntBehavior : IFishBehavior
{
    public BehaviorKind Kind => BehaviorKind.Hunt;

    public float MinCommitSeconds => 0.30f;

    public float InertiaBonus => 4f;

    public float Evaluate(FishBrainContext ctx)
    {
        var target = ResolveTarget(ctx);
        if (target == null)
            return 0f;

        // 残血且附近有肉时，非狂暴鱼让位给觅食回血
        if (ctx.Self.InjuryRatio > 0.55f && !ctx.Self.IsInnateAggressive(ctx.Rules) && ctx.Sense.NearestMeat != null)
            return 52f;

        var effAggression = ctx.Stats.Get(StatId.Aggression);
        return 54f + (effAggression * 14f) + ctx.Stats.Get(StatId.HuntScoreBonus);
    }

    public void OnEnter(FishBrainContext ctx)
    {
        var target = ResolveTarget(ctx);
        ctx.Memory.CommittedHuntTarget = target;
        if (target != null && ctx.Attack.PlannedMove == null)
            ctx.Attack.PlanApproachMove(ctx.Stats, ctx.Arena.Random);
    }

    public void Tick(FishBrainContext ctx, double dt)
    {
        var target = ResolveTarget(ctx);
        if (target == null)
        {
            ctx.Memory.CommittedHuntTarget = null;
            return;
        }

        ctx.Memory.CommittedHuntTarget = target;
        if (ctx.Attack.PlannedMove == null)
            ctx.Attack.PlanApproachMove(ctx.Stats, ctx.Arena.Random);
        FishBehaviorSet.StepChase(ctx, target, dt, isRetaliation: false);
    }

    public void OnExit(FishBrainContext ctx)
    {
        ctx.Memory.CommittedHuntTarget = null;
    }

    private static CombatFish? ResolveTarget(FishBrainContext ctx)
    {
        var maxChase = Mathf.Max(ctx.Rules.ComputeAcquireRange(ctx.Stats.Get(StatId.Aggression)) * 1.4f, 340f);
        var committed = ctx.Memory.CommittedHuntTarget;
        if (committed != null && committed.Alive && ctx.Self.Position.DistanceTo(committed.Position) <= maxChase)
            return committed;

        if (ctx.Memory.AttackCooldown <= 0d && ctx.Sense.BestPrey is { Alive: true } prey)
            return prey;

        return null;
    }
}

/// <summary>受击反击与绝境反扑：记住攻击者，在追击距离内展开报复。</summary>
internal sealed class RetaliateBehavior : IFishBehavior
{
    public BehaviorKind Kind => BehaviorKind.Retaliate;

    public float MinCommitSeconds => 0.35f;

    public float InertiaBonus => 5f;

    public float Evaluate(FishBrainContext ctx)
    {
        var memory = ctx.Memory;

        // 1. 刚结束受击硬直且判定应当反击（分数高于 Forage 上限 100f）
        if (memory.PendingRecoilReaction
            && memory.Attacker is { Alive: true }
            && !FishBehaviorSet.ShouldFleeAfterHit(ctx))
        {
            return 105f;
        }

        // 2. 逃逸中被逼入墙角无法脱身：直接高分抢占 Flee，不依赖注册顺序或脏中转字段
        if (FishBehaviorSet.IsCorneredReversalReady(ctx))
            return 105f;

        // 3. 已处于反击态时只检验当前 RetaliationTarget；失效立刻归零走 OnExit，杜绝死锁
        if (ctx.Self.CurrentBehavior != BehaviorKind.Retaliate)
            return 0f;

        var active = memory.RetaliationTarget;
        if (active == null || !active.Alive || ctx.Self.Position.DistanceTo(active.Position) > 500f)
            return 0f;

        if (ctx.Self.InjuryRatio > 0.55f && !ctx.Self.IsInnateAggressive(ctx.Rules) && ctx.Sense.NearestMeat != null)
            return 54f;

        return 76f;
    }

    public void OnEnter(FishBrainContext ctx)
    {
        var memory = ctx.Memory;
        var fromRecoil = memory.PendingRecoilReaction;
        memory.PendingRecoilReaction = false;

        memory.RetaliationTarget = memory.Attacker;
        ctx.Attack.PlanApproachMove(ctx.Stats, ctx.Arena.Random);
        ctx.Self.RecordRetaliationStart();

        if (fromRecoil)
            ctx.Locomotion.TryStartBurst(durationScale: 0.75f, emergency: true, ctx.Stats, ctx.Arena);
    }

    public void Tick(FishBrainContext ctx, double dt)
    {
        var target = ctx.Memory.RetaliationTarget;
        if (target == null || !target.Alive || ctx.Self.Position.DistanceTo(target.Position) > 500f)
        {
            ctx.Memory.RetaliationTarget = null;
            return;
        }

        if (ctx.Attack.PlannedMove == null)
            ctx.Attack.PlanApproachMove(ctx.Stats, ctx.Arena.Random);
        FishBehaviorSet.StepChase(ctx, target, dt, isRetaliation: true);
    }

    public void OnExit(FishBrainContext ctx)
    {
        ctx.Memory.RetaliationTarget = null;
        ctx.Memory.PendingRecoilReaction = false;
    }
}

/// <summary>受惊/受击/被威慑逃逸：爆发冲向动态采样的开阔安全区；抵达后追兵仍在附近则自动重选安全点。</summary>
internal sealed class FleeBehavior : IFishBehavior
{
    public BehaviorKind Kind => BehaviorKind.Flee;

    public float MinCommitSeconds => 0.30f;

    public float InertiaBonus => 4f;

    public float Evaluate(FishBrainContext ctx)
    {
        var memory = ctx.Memory;

        // 1. 刚结束受击硬直且判定应当逃跑（高于 Forage 上限 100f）
        if (memory.PendingRecoilReaction && FishBehaviorSet.ShouldFleeAfterHit(ctx))
            return 105f;

        // 2. 被强势对手威慑逼退（高于 Forage 上限 100f，确保真正执行退让）
        if (memory.PendingThreatYield)
            return 102f;

        // 3. 已经在逃逸中（严格纯只读判断）
        if (ctx.Self.CurrentBehavior == BehaviorKind.Flee)
        {
            if (memory.FleeTimer <= 0d)
                return 0f;

            var attacker = memory.Attacker;
            var safeDistSq = attacker == null || !attacker.Alive
                ? 999999f
                : ctx.Self.Position.DistanceSquaredTo(attacker.Position);
            var reachedSafe = ctx.Self.Position.DistanceSquaredTo(memory.FleeSafePoint) < 42f * 42f;
            if (reachedSafe && safeDistSq > 260f * 260f)
                return 0f;

            // 爆发与威慑护航结束后，若顺路有肉且需要回血，允许觅食接管
            if (!ctx.Locomotion.IsBursting
                && memory.ThreatYieldGraceTimer <= 0d
                && ctx.Sense.NearestMeat != null
                && ctx.Self.InjuryRatio >= ctx.Stats.Get(StatId.MeatSeekInjuryThreshold))
            {
                return 55f;
            }

            return 85f;
        }

        // 4. 侧线水流警觉：平静巡游/悬停时感应到近处高速冲来的大鱼或暴起鱼
        var calm = ctx.Self.CurrentBehavior is BehaviorKind.Wander or BehaviorKind.Hover;
        if (calm && ctx.Sense.LateralThreat != null)
            return 88f;

        return 0f;
    }

    public void OnEnter(FishBrainContext ctx)
    {
        var memory = ctx.Memory;
        var fromYield = memory.PendingThreatYield;
        var fromRecoil = memory.PendingRecoilReaction;
        memory.PendingThreatYield = false;
        memory.PendingRecoilReaction = false;

        if (!fromYield && !fromRecoil && ctx.Sense.LateralThreat != null)
        {
            ctx.Self.RecordLateralLineAlert();
            memory.Attacker = ctx.Sense.LateralThreat;
            memory.AggroTimer = 3.0d;
        }

        memory.FleeSafePoint = FishPerception.PickSafeSpot(ctx.Self, ctx.Arena);
        memory.FleeTimer = fromYield
            ? 1.4d + (ctx.Arena.NextDouble() * 0.5d)
            : 1.6d + (ctx.Arena.NextDouble() * 0.6d);
        memory.ThreatYieldGraceTimer = fromYield ? 0.75d : 0d;
        ctx.Self.RecordFleeStart();

        if (!fromYield)
            ctx.Locomotion.TryStartBurst(durationScale: 1.15f, emergency: true, ctx.Stats, ctx.Arena);
    }

    public void Tick(FishBrainContext ctx, double dt)
    {
        var memory = ctx.Memory;
        memory.FleeTimer -= dt;

        // 若已冲抵当前安全点但追兵仍在 260px 内，立刻重选新安全点避免原地绕点折返
        if (ctx.Self.Position.DistanceSquaredTo(memory.FleeSafePoint) < 42f * 42f)
        {
            var attacker = memory.Attacker;
            var pursuerNear = attacker != null
                && attacker.Alive
                && ctx.Self.Position.DistanceSquaredTo(attacker.Position) <= 260f * 260f;
            if (pursuerNear)
                memory.FleeSafePoint = FishPerception.PickSafeSpot(ctx.Self, ctx.Arena);
            else
                memory.FleeTimer = 0d;
        }

        var toSafe = memory.FleeSafePoint - ctx.Self.Position;
        var dir = toSafe.LengthSquared() < 9f ? Vector2.Right.Rotated(ctx.Self.Heading) : toSafe.Normalized();
        var speed = ctx.Stats.Get(StatId.BaseSpeed);
        var fleeSpeed = ctx.Locomotion.IsBursting
            ? speed * ctx.Stats.Get(StatId.BurstSpeedMultiplier) * 1.05f
            : speed * 0.95f;
        ctx.Locomotion.SteerSideView(
            dir,
            fleeSpeed,
            (float)dt,
            ctx.Arena,
            ctx.Self,
            ctx.Stats,
            ctx.Rules,
            ctx.Rules.FleeMaxPitchRad,
            ctx.Rules.FleeFlipCooldown);
    }

    public void OnExit(FishBrainContext ctx)
    {
        ctx.Memory.FleeTimer = 0d;
        ctx.Memory.ThreatYieldGraceTimer = 0d;
        ctx.Memory.PendingThreatYield = false;
    }
}

/// <summary>寻肉与抢食回血：依赖视野或肉味扩散羽流感知肉块，原目标被抢走时自动无缝切向下一块肉。</summary>
internal sealed class ForageBehavior : IFishBehavior
{
    public BehaviorKind Kind => BehaviorKind.Forage;

    public float MinCommitSeconds => 0.30f;

    public float InertiaBonus => 4f;

    public float Evaluate(FishBrainContext ctx)
    {
        var meat = ResolveMeat(ctx);
        if (meat == null)
            return 0f;

        var seekThreshold = ctx.Stats.Get(StatId.MeatSeekInjuryThreshold);
        if (ctx.Memory.MeatTarget == null && ctx.Self.InjuryRatio < seekThreshold)
            return 0f;

        var scavengerBonus = seekThreshold <= 0f ? 6f : 0f;
        return 64f + (ctx.Self.InjuryRatio * 30f) + scavengerBonus;
    }

    public void OnEnter(FishBrainContext ctx)
    {
        ctx.Memory.MeatTarget = ResolveMeat(ctx);
    }

    public void Tick(FishBrainContext ctx, double dt)
    {
        var meat = ResolveMeat(ctx);
        ctx.Memory.MeatTarget = meat;
        if (meat == null)
            return;

        var to = meat.Position - ctx.Self.Position;
        var dist = to.Length();
        var eatDist = ctx.Stats.Get(StatId.Radius) + meat.Radius + 16f;
        if (dist <= eatDist)
        {
            var healed = meat.Consume();
            if (healed > 0f)
                ctx.Self.ApplyMealHeal(ctx.Arena, healed);

            ctx.Memory.MeatTarget = null;
            var snoutPos = ctx.Self.Position + (Vector2.Right.Rotated(ctx.Self.Heading) * ctx.Stats.Get(StatId.BodyHalfLength) * 0.7f);
            ctx.Arena.SpawnBubbles(snoutPos, count: 3, spread: 10f);
            ctx.Self.BeginUtilityClip(ctx.Arena, OpenOceanFish.BiteClip);
            return;
        }

        if (dist > eatDist + 30f && dist < 210f && FishPerception.HasMeatCompetitor(ctx.Self, ctx.Arena, meat.Position))
            ctx.Locomotion.TryStartBurst(durationScale: 0.65f, emergency: false, ctx.Stats, ctx.Arena);

        var dir = dist > 1f ? to / dist : Vector2.Right.Rotated(ctx.Self.Heading);
        var speed = ctx.Stats.Get(StatId.BaseSpeed);
        var forageSpeed = ctx.Locomotion.IsBursting
            ? speed * ctx.Stats.Get(StatId.BurstSpeedMultiplier) * 0.92f
            : speed * 0.95f;
        var maxPitch = dist > 140f ? ctx.Rules.ForageFarMaxPitchRad : ctx.Rules.ForageCloseMaxPitchRad;
        ctx.Locomotion.SteerSideView(
            dir,
            forageSpeed,
            (float)dt,
            ctx.Arena,
            ctx.Self,
            ctx.Stats,
            ctx.Rules,
            maxPitch,
            ctx.Rules.ForageFlipCooldown);
    }

    public void OnExit(FishBrainContext ctx)
    {
        ctx.Memory.MeatTarget = null;
    }

    private static MeatChunk? ResolveMeat(FishBrainContext ctx)
    {
        if (ctx.Memory.MeatTarget is { Available: true } active)
            return active;
        return ctx.Sense.NearestMeat is { Available: true } sensed ? sensed : null;
    }
}

/// <summary>一击脱离（Hit &amp; Disengage）：命中后顺势划开空当重整站位，消除贴脸互蹭。</summary>
internal sealed class DisengageBehavior : IFishBehavior
{
    public BehaviorKind Kind => BehaviorKind.Disengage;

    public float MinCommitSeconds => 0.25f;

    public float InertiaBonus => 4f;

    public float Evaluate(FishBrainContext ctx) =>
        ctx.Memory.DisengageTimer > 0d
        && ctx.Self.Position.DistanceSquaredTo(ctx.Memory.DisengagePoint) >= 38f * 38f
            ? 82f
            : 0f;

    public void OnEnter(FishBrainContext ctx) { }

    public void Tick(FishBrainContext ctx, double dt)
    {
        ctx.Memory.DisengageTimer -= dt;
        var to = ctx.Memory.DisengagePoint - ctx.Self.Position;
        var dir = to.LengthSquared() < 9f ? Vector2.Right.Rotated(ctx.Self.Heading) : to.Normalized();
        ctx.Locomotion.SteerSideView(
            dir,
            ctx.Stats.Get(StatId.BaseSpeed) * 1.05f,
            (float)dt,
            ctx.Arena,
            ctx.Self,
            ctx.Stats,
            ctx.Rules,
            ctx.Rules.DisengageMaxPitchRad,
            ctx.Rules.DisengageFlipCooldown);
    }

    public void OnExit(FishBrainContext ctx)
    {
        ctx.Memory.DisengageTimer = 0d;
    }
}
