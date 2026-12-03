using Godot;

namespace SlimFramework.CutoutSkeletonDemo.Simulation;

internal readonly record struct ClipFinishResult(
    bool Finished,
    bool WasRecoil,
    bool LandedStrike,
    AttackMoveDef? CompletedMove,
    CombatFish? StrikeTarget);

/// <summary>
/// 攻击与原子动作执行器：完全依据 <see cref="AttackMoveDef"/> 驱动前摇/突进/尾流/命中窗/击退/顿帧，
/// 同时承接非伤害动作片段（如 Recoil 硬直与吃肉 Bite）。
/// </summary>
internal sealed class AttackExecutor
{
    private readonly AttackCatalog _catalog;
    private double _timer;
    private double _length;
    private float _dashTrailCooldown;
    private bool _hitDone;
    private bool _windupSquashFired;
    private bool _surgeSquashFired;
    private CombatFish? _actualHitVictim;

    public AttackExecutor(AttackCatalog? catalog = null)
    {
        _catalog = catalog ?? AttackCatalog.Default;
    }

    public bool IsActive => ActiveClip != null;

    public string? ActiveClip { get; private set; }

    public AttackMoveDef? CurrentMove { get; private set; }

    public bool DealsDamage { get; private set; }

    public CombatFish? Target { get; private set; }

    public AttackMoveDef? PlannedMove { get; private set; }

    public void PlanApproachMove(StatSheet stats, Random random) =>
        PlannedMove = _catalog.RollPlannedMove(stats, random);

    public AttackMoveDef? TrySelectStrikeMove(CombatFish self, CombatFish target, float dist, float facingDot) =>
        _catalog.MatchTriggerMove(
            self.Stats,
            target.Stats.Get(StatId.BodyHalfLength),
            dist,
            facingDot,
            PlannedMove);

    public bool HasSuperArmor(StatSheet stats) =>
        IsActive
        && CurrentMove?.SuperArmorStat is StatId armorStat
        && stats.Get(armorStat) >= 0.5f;

    public void BeginStrike(CombatFish self, FishArena arena, AttackMoveDef move, CombatFish target)
    {
        Target = target;
        CurrentMove = move;
        ActiveClip = move.ClipName;
        DealsDamage = true;
        _hitDone = false;
        _actualHitVictim = null;
        _windupSquashFired = false;
        _surgeSquashFired = false;
        _timer = 0d;
        _dashTrailCooldown = 0f;
        _length = arena.Clips.Get(move.ClipName).Length;
        arena.NotifyAttack(move.ClipName);
        self.Presenter.PlayClip(move.ClipName, OpenOceanFish.SuspendsSpineSine(move.ClipName));
    }

    public void BeginUtilityClip(CombatFish self, FishArena arena, string clipName)
    {
        Target = null;
        CurrentMove = null;
        ActiveClip = clipName;
        DealsDamage = false;
        _hitDone = false;
        _actualHitVictim = null;
        _windupSquashFired = false;
        _surgeSquashFired = false;
        _timer = 0d;
        _dashTrailCooldown = 0f;
        _length = arena.Clips.Get(clipName).Length;
        self.Presenter.PlayClip(clipName, OpenOceanFish.SuspendsSpineSine(clipName));
    }

    public void CancelOnKnockout()
    {
        ActiveClip = null;
        CurrentMove = null;
        DealsDamage = false;
        Target = null;
        PlannedMove = null;
        _actualHitVictim = null;
        _hitDone = false;
        _timer = 0d;
    }

    public ClipFinishResult Step(CombatFish self, FishArena arena, TankRules rules, double dt)
    {
        if (!IsActive)
            return default;

        _timer += dt;
        var fdt = (float)dt;
        if (_dashTrailCooldown > 0f)
            _dashTrailCooldown = Mathf.Max(0f, _dashTrailCooldown - fdt);

        var progress = _length > 0d ? _timer / _length : 1d;
        Vector2? trackPos = DealsDamage && Target is { Alive: true } ? Target.Position : null;

        self.Locomotion.StepClipMotion(
            fdt,
            CurrentMove,
            progress,
            trackPos,
            self.Stats,
            rules,
            arena);

        // 按阶段边沿一次性触发前摇/突进挤压，避免每帧覆盖命中反馈挤压
        if (CurrentMove != null)
        {
            if (!_windupSquashFired
                && CurrentMove.WindupEndProgress > 0d
                && progress < CurrentMove.WindupEndProgress
                && CurrentMove.WindupSquash.HasValue)
            {
                _windupSquashFired = true;
                self.Presenter.TriggerSquash(CurrentMove.WindupSquash.Value, CurrentMove.WindupSquashDuration);
            }

            if (!_surgeSquashFired
                && progress >= CurrentMove.WindupEndProgress
                && progress < CurrentMove.SurgeSquashEndProgress
                && CurrentMove.SurgeSquash.HasValue)
            {
                _surgeSquashFired = true;
                self.Presenter.TriggerSquash(CurrentMove.SurgeSquash.Value, CurrentMove.SurgeSquashDuration);
            }
        }

        var forward = Vector2.Right.Rotated(self.Heading);
        if (CurrentMove != null
            && CurrentMove.EmitDashStreaks
            && progress >= CurrentMove.WindupEndProgress
            && progress < CurrentMove.DashStreakEndProgress
            && _dashTrailCooldown <= 0f)
        {
            _dashTrailCooldown = CurrentMove.DashStreakInterval;
            var wakePos = self.Position - (forward * self.Stats.Get(StatId.BodyHalfLength) * 0.65f);
            arena.SpawnDashStreak(wakePos, forward);
        }

        if (DealsDamage && !_hitDone && CurrentMove != null)
        {
            var victim = TrySpatialHit(self, arena, CurrentMove, forward, progress);
            if (victim != null)
            {
                _hitDone = true;
                _actualHitVictim = victim;
            }
        }

        if (_timer < _length)
            return default;

        var wasRecoil = ActiveClip == OpenOceanFish.RecoilClip;
        var landedStrike = DealsDamage && _hitDone;
        var completedMove = CurrentMove;
        var strikeTarget = _actualHitVictim ?? Target;

        ActiveClip = null;
        CurrentMove = null;
        DealsDamage = false;
        Target = null;
        PlannedMove = null;
        _actualHitVictim = null;

        self.Locomotion.EnsureMinForwardSpeed(self.Stats);
        self.Presenter.ResumeSwim();

        return new ClipFinishResult(
            Finished: true,
            WasRecoil: wasRecoil,
            LandedStrike: landedStrike,
            CompletedMove: completedMove,
            StrikeTarget: strikeTarget);
    }

    private static CombatFish? TrySpatialHit(CombatFish self, FishArena arena, AttackMoveDef move, Vector2 forward, double progress)
    {
        if (progress < move.ActiveStartProgress || progress > move.ActiveEndProgress)
            return null;

        var reach = self.Stats.Get(move.HitReachStat);
        var victim = FindHitInArc(self, arena, forward, move.HitMinDot, move.HitMaxDot, reach);
        if (victim == null)
            return null;

        var attackAxis = forward * move.ContactAxisSign;
        var contact = ContactPoint(self, victim, attackAxis);
        var damage = self.Stats.Get(move.DamageStat);
        var knockback = move.KnockbackBase * self.Stats.Get(move.KnockbackScaleStat);

        var killed = victim.TakeHit(
            arena,
            self,
            damage,
            self.Position,
            knockback,
            move.CanInterruptTarget,
            move.VictimHitstop,
            move.VictimShake);

        arena.SpawnHitEffect(contact, victim.Position - self.Position, move.ImpactVfx, isKill: killed);
        var attackerHitstop = killed ? move.KillHitstop : move.AttackerHitstop;
        self.Presenter.TriggerImpactJuice(attackerHitstop, 2.2f, new Vector2(0.90f, 1.12f), 0.12f);
        self.Locomotion.ApplyRecoilShove(-attackAxis, move.AttackerRecoilSpeed);
        return victim;
    }

    private static Vector2 ContactPoint(CombatFish self, CombatFish victim, Vector2 attackAxis)
    {
        var mid = (self.Position + victim.Position) * 0.5f;
        var tip = self.Position + (attackAxis * self.Stats.Get(StatId.BodyHalfLength) * 0.75f);
        return (mid + tip) * 0.5f;
    }

    private static CombatFish? FindHitInArc(
        CombatFish self,
        FishArena arena,
        Vector2 forward,
        float minDot,
        float maxDot,
        float reach)
    {
        CombatFish? best = null;
        var bestDistSq = float.MaxValue;
        foreach (var other in arena.Fish)
        {
            if (!other.Alive || ReferenceEquals(other, self))
                continue;
            var delta = other.Position - self.Position;
            var distSq = delta.LengthSquared();
            var limit = reach + other.Stats.Get(StatId.BodyHalfLength);
            if (distSq > limit * limit)
                continue;
            var dot = distSq < 1f ? 1f : forward.Dot(delta / Mathf.Sqrt(distSq));
            if (dot < minDot || dot > maxDot)
                continue;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = other;
            }
        }

        return best;
    }
}
