using Godot;
using SlimFramework.CutoutSkeleton;
using SlimFramework.CutoutSkeletonDemo.Simulation;

namespace SlimFramework.CutoutSkeletonDemo;

/// <summary>
/// 单条战斗鱼的薄协调者：组装属性表、生物感知器、侧视运动学、效用大脑、攻击执行器与 Godot 表现壳。
/// 所有数值修饰、招式参数与行为规则分别托管在 Simulation/ 各独立模块中。
/// </summary>
internal sealed class CombatFish
{
    private readonly FishPerception _perception = new();
    private readonly UtilityBrain _brain;
    private bool _alive = true;

    public CombatFish(
        CutoutRig rig,
        int bodyTier,
        FishGenes genes,
        StatSheet stats,
        string species,
        Node statusParent,
        AttackCatalog? attacks = null,
        Color? depthTint = null)
    {
        BodyTier = bodyTier;
        Genes = genes;
        Stats = stats;
        Species = species;
        MaxHp = stats.Get(StatId.MaxHp);
        Hp = MaxHp;

        Presenter = new FishPresenter(rig, statusParent, depthTint);
        Locomotion = new FishLocomotion();
        Blackboard = new FishBlackboard();
        Attack = new AttackExecutor(attacks);
        _brain = new UtilityBrain(FishBehaviorSet.CreateDefault());
    }

    public CutoutRig Rig => Presenter.Rig;

    public FishPresenter Presenter { get; }

    public FishLocomotion Locomotion { get; }

    public FishBlackboard Blackboard { get; }

    public FishSenseSnapshot Sense => _perception.Snapshot;

    public AttackExecutor Attack { get; }

    public int BodyTier { get; }

    public FishGenes Genes { get; }

    public StatSheet Stats { get; }

    public string Species { get; }

    public float MaxHp { get; }

    public float Hp { get; private set; }

    public float InjuryRatio => Mathf.Clamp(1f - (Hp / Mathf.Max(MaxHp, 1f)), 0f, 1f);

    public bool Alive => _alive;

    public bool IsAttacking => Attack.IsActive;

    public bool DealsDamage => Attack.DealsDamage;

    public string? ActiveClip => Attack.ActiveClip;

    public BehaviorKind CurrentBehavior => _brain.CurrentKind;

    public int Kills { get; private set; }

    public int MealsEaten { get; private set; }

    public int ProactiveAttacks { get; private set; }

    public int ProactiveAttacksWhileClean { get; private set; }

    public int RetaliationStarts { get; private set; }

    public int BurstStarts => Locomotion.BurstStarts;

    public int FleeStarts { get; private set; }

    public int HoverStarts { get; private set; }

    public int ThreatDisplayStarts { get; private set; }

    public int ThreatYields { get; private set; }

    public int LateralLineAlerts { get; private set; }

    public int YawFlipCount => Locomotion.YawFlipCount;

    public bool IsBursting => Locomotion.IsBursting;

    public float CurrentForwardSpeed => Locomotion.ForwardSpeed;

    public int FlashStarts => Presenter.FlashStarts;

    public float FlashAmount => Presenter.FlashAmount;

    public float InjuryAmount => Presenter.InjuryAmount;

    public Vector2 Position => Locomotion.Position;

    public float Heading => Locomotion.Heading;

    public float MaxAbsPitchObserved => Locomotion.MaxAbsPitchObserved;

    public bool IsInnatePassive(TankRules rules) =>
        Stats.GetStatic(StatId.Aggression) < rules.PassiveAggressionCeiling;

    public bool IsInnateAggressive(TankRules rules) =>
        Stats.GetStatic(StatId.Aggression) >= rules.ProactiveAggressionThreshold;

    public (Vector2 FrontCenter, float FrontRadius, Vector2 RearCenter, float RearRadius) GetCollisionCapsules() =>
        Locomotion.GetCollisionCapsules(Stats);

    public void ApplyCollisionPush(Vector2 delta, FishArena arena)
    {
        if (!_alive)
            return;
        Locomotion.ApplyCollisionPush(delta, arena);
        Presenter.SyncPosition(Locomotion.Position);
    }

    public void Boot(FishArena arena)
    {
        Locomotion.Boot(Rig.Root.Position, Rig.Root.Rotation, Stats, arena.Random);
        Blackboard.WanderPoint = FishPerception.PickWanderPoint(this, arena);
        Blackboard.WanderTimer = 1.0d + (arena.NextDouble() * 1.6d);
        Blackboard.BreathPhase = (float)(arena.NextDouble() * Mathf.Tau);
        Presenter.Boot(Locomotion);
        SyncOverlayNow();
    }

    public void DisposeOverlay() => Presenter.DisposeOverlay();

    public void FaceForSmoke(float heading, bool bellyUp) => Presenter.FaceForSmoke(heading, bellyUp);

    public void Step(double dt, FishArena arena)
    {
        if (!_alive && Presenter.IsCorpseGone)
            return;

        var fdt = (float)dt;
        var rules = arena.Rules;
        Presenter.DecayShaders(fdt);

        if (Presenter.StepHitstop(fdt))
        {
            SyncOverlayNow();
            return;
        }

        Locomotion.ApplyShove(fdt, arena);
        Presenter.SyncPosition(Locomotion.Position);

        if (!_alive)
        {
            Presenter.StepImpactVisuals(fdt);
            Locomotion.Sink(fdt, arena);
            Presenter.StepCorpseFade(fdt, Locomotion.Position);
            SyncOverlayNow();
            return;
        }

        Blackboard.TickTimers(dt);
        var highRegen = CurrentBehavior is BehaviorKind.Wander or BehaviorKind.Hover;
        Locomotion.StepTimers(fdt, Stats, rules, canRegenStamina: !Attack.IsActive, highRegen: highRegen);

        var ctx = new FishBrainContext(this, arena, rules);
        if (Attack.IsActive)
        {
            _perception.SyncDynamicStats(this, arena, rules);
            var finish = Attack.Step(this, arena, rules, dt);
            Presenter.SyncFacing(Locomotion, alive: true);
            Presenter.SyncPosition(Locomotion.Position);
            if (finish.Finished)
                HandleClipFinished(ctx, finish);
        }
        else
        {
            _perception.Refresh(this, arena, rules);
            _brain.Tick(ctx, dt);
            Presenter.SyncFacing(Locomotion, alive: true);
            Presenter.SyncPosition(Locomotion.Position);
        }

        Presenter.StepImpactVisuals(fdt);
        Presenter.UpdateTailCadence(fdt, Locomotion, CurrentBehavior, Stats);
        SyncOverlayNow();
    }

    public bool TakeHit(
        FishArena arena,
        CombatFish? attacker,
        float damage,
        Vector2 from,
        float knockbackSpeed,
        bool canInterruptTarget,
        float hitstopSeconds,
        float shakeMag)
    {
        if (!_alive)
            return false;

        var rules = arena.Rules;
        Hp = Mathf.Max(0f, Hp - damage);
        arena.AddBloodPollution(damage * rules.HitPollutionPerDamage);
        arena.EmitBloodScent(Position, Mathf.Clamp(damage * rules.HitScentPerDamage, 0.35f, 0.90f));
        Presenter.StartFlash();
        Presenter.SetInjuryTint(InjuryRatio);

        var isKill = Hp <= 0f;
        Presenter.TriggerImpactJuice(isKill ? 0.095f : hitstopSeconds, isKill ? 7.5f : shakeMag, new Vector2(0.82f, 1.20f), 0.16f);
        Locomotion.ApplyKnockback(from, knockbackSpeed, Stats.Get(StatId.Mass), isKill, rules);

        if (isKill)
        {
            if (attacker != null && !ReferenceEquals(attacker, this))
                attacker.RegisterKill();
            KnockOut(arena);
            return true;
        }

        if (attacker != null && !ReferenceEquals(attacker, this) && attacker.Alive)
        {
            Blackboard.Attacker = attacker;
            Blackboard.AggroTimer = rules.AggroMemorySeconds;
        }

        if (!Attack.IsActive && CurrentBehavior == BehaviorKind.Flee)
            return false;

        if (!Attack.IsActive || (canInterruptTarget && !Attack.HasSuperArmor(Stats)))
            BeginUtilityClip(arena, OpenOceanFish.RecoilClip);
        return false;
    }

    public float IntimidationScore(float localArousal, TankRules rules)
    {
        var effAggression = Mathf.Clamp(
            Stats.GetStatic(StatId.Aggression) + (localArousal * rules.PollutionAggressionGain),
            0f,
            1f);
        var size = Stats.Get(StatId.UniformScale) / CleanerFish.CombatScale;
        return (size * 1.15f) + (effAggression * 0.70f) + ((1f - InjuryRatio) * 0.45f);
    }

    public void YieldToThreat(CombatFish dominant, FishArena arena)
    {
        if (!_alive || Attack.IsActive)
            return;

        var ctx = new FishBrainContext(this, arena, arena.Rules);
        _brain.SuspendForAction(ctx);
        Blackboard.ClearCompetingForThreatYield();
        Blackboard.Attacker = dominant;
        Blackboard.AggroTimer = 3.0d;
        Blackboard.PendingThreatYield = true;

        _perception.Refresh(this, arena, arena.Rules);
        _brain.ReevaluateImmediate(ctx);
        // 瞬态事件同帧消费后立即清零，避免跨帧滞留
        Blackboard.PendingThreatYield = false;
    }

    internal void BeginStrike(FishArena arena, AttackMoveDef move, CombatFish target, bool isRetaliation)
    {
        if (!_alive || !target.Alive)
            return;

        if (!isRetaliation)
        {
            ProactiveAttacks++;
            if (arena.Pollution < 0.05f)
                ProactiveAttacksWhileClean++;
        }

        _brain.SuspendForAction(new FishBrainContext(this, arena, arena.Rules));
        Attack.BeginStrike(this, arena, move, target);
    }

    internal void BeginUtilityClip(FishArena arena, string clipName)
    {
        if (!_alive)
            return;
        _brain.SuspendForAction(new FishBrainContext(this, arena, arena.Rules));
        Attack.BeginUtilityClip(this, arena, clipName);
    }

    internal void ApplyMealHeal(FishArena arena, float healed)
    {
        Hp = Mathf.Min(MaxHp, Hp + healed);
        MealsEaten++;
        Presenter.StartHealFlash();
        Presenter.SetInjuryTint(InjuryRatio);
        arena.NotifyMeatConsumed(healed);
    }

    internal void RecordHoverStart() => HoverStarts++;

    internal void RecordThreatDisplayStart() => ThreatDisplayStarts++;

    internal void RecordThreatYield() => ThreatYields++;

    internal void RecordRetaliationStart() => RetaliationStarts++;

    internal void RecordFleeStart() => FleeStarts++;

    internal void RecordLateralLineAlert() => LateralLineAlerts++;

    internal void SyncOverlayNow() =>
        Presenter.SyncStatusOverlay(
            Position,
            Stats.Get(StatId.Radius),
            _alive,
            Hp,
            MaxHp,
            CurrentBehavior,
            dealsDamage: Attack.DealsDamage,
            isRecoiling: Attack.ActiveClip == OpenOceanFish.RecoilClip,
            isEating: Attack.IsActive && !Attack.DealsDamage && Attack.ActiveClip == OpenOceanFish.BiteClip,
            isPassive: Genes.IsPassive);

    internal void PrepareFadeForSmoke()
    {
        if (_alive)
            KnockOutSilent();
        Presenter.ResetFadeForSmoke();
    }

    private void RegisterKill() => Kills++;

    private void HandleClipFinished(FishBrainContext ctx, ClipFinishResult finish)
    {
        // 仅真实攻击招式写入攻击冷却，且不缩短已有的更长冷却（如威慑退让冷却）
        if (finish.CompletedMove != null)
        {
            var whiffed = !finish.LandedStrike && finish.CompletedMove.WhiffCooldown.HasValue;
            var cd = whiffed
                ? finish.CompletedMove.WhiffCooldown!.Value
                : Mathf.Lerp(0.68f, 0.42f, Stats.Get(StatId.Aggression));
            Blackboard.AttackCooldown = Math.Max(Blackboard.AttackCooldown, cd);
        }

        if (finish.WasRecoil && Blackboard.Attacker is { Alive: true })
        {
            Blackboard.PendingRecoilReaction = true;
        }
        else if (finish.LandedStrike && finish.StrikeTarget is { Alive: true } target && finish.CompletedMove != null)
        {
            var awayX = Position.X >= target.Position.X ? 1f : -1f;
            var offsetY = ((float)(ctx.Arena.NextDouble() * 2.0) - 1.0f) * 90f;
            Blackboard.DisengagePoint = ctx.Arena.Clamp(Position + new Vector2(awayX * finish.CompletedMove.DisengageDistance, offsetY));
            Blackboard.DisengageTimer = finish.CompletedMove.DisengageMinSeconds
                + (ctx.Arena.NextDouble() * finish.CompletedMove.DisengageExtraSeconds);
        }

        _perception.Refresh(this, ctx.Arena, ctx.Rules);
        _brain.ReevaluateImmediate(ctx);
        // 瞬态事件当帧必清，防止任何边界情况下泄漏到后续帧
        Blackboard.PendingRecoilReaction = false;
    }

    private void KnockOut(FishArena arena)
    {
        _brain.SuspendForAction(new FishBrainContext(this, arena, arena.Rules));
        _alive = false;
        Hp = 0f;
        Blackboard.ClearOnKnockout();
        Attack.CancelOnKnockout();
        Locomotion.SnapYawToFacing();
        Presenter.EnterKnockoutVisuals(Locomotion, silent: false);
        Presenter.SetInjuryTint(1f);
        arena.SpawnMeat(Position, Genes, Stats);
    }

    private void KnockOutSilent()
    {
        _alive = false;
        Hp = 0f;
        Blackboard.ClearOnKnockout();
        Attack.CancelOnKnockout();
        Locomotion.SnapYawToFacing();
        Presenter.EnterKnockoutVisuals(Locomotion, silent: true);
    }
}
