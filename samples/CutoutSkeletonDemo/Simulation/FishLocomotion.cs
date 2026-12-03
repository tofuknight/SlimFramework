using Godot;

namespace SlimFramework.CutoutSkeletonDemo.Simulation;

/// <summary>
/// 侧视水族箱运动与物理模块：
/// 负责水平 3D 翻身（FacingSign + YawVisual）、严格受限的俯仰角、最低前进速度与转弯半径、
/// 爆发-滑行体力节奏、悬停阻尼、攻击前摇/突进位移以及击退/碰撞解算。
/// 不持有任何 AI 决策或 Godot 视觉节点引用。
/// </summary>
internal sealed class FishLocomotion
{
    private Vector2 _shoveDir;
    private float _shoveSpeed;
    private float _shoveLeft;
    private float _shoveDuration = 0.18f;

    public Vector2 Position { get; private set; }

    public int FacingSign { get; private set; } = 1;

    public float YawVisual { get; private set; } = 1f;

    public float YawFlipCooldown { get; private set; }

    public float Pitch { get; private set; }

    public float PitchVelocity { get; private set; }

    public float Heading { get; private set; }

    public float ForwardSpeed { get; private set; }

    public float Stamina { get; private set; } = 1f;

    public float BurstLeft { get; private set; }

    public float BurstCooldown { get; private set; }

    public float CoastPhase { get; private set; }

    public bool IsBursting => BurstLeft > 0f;

    public bool IsYawTurning => Mathf.Abs(YawVisual) < 0.92f;

    public float MaxAbsPitchObserved { get; private set; }

    public int YawFlipCount { get; private set; }

    public int BurstStarts { get; private set; }

    public static float ComposeHeading(int facingSign, float pitch) =>
        facingSign >= 0 ? pitch : Mathf.Wrap(Mathf.Pi - pitch, -Mathf.Pi, Mathf.Pi);

    public void Boot(Vector2 startPos, float initialRotation, StatSheet stats, Random random)
    {
        Position = startPos;
        var initial = Mathf.Wrap(initialRotation, -Mathf.Pi, Mathf.Pi);
        FacingSign = Mathf.Cos(initial) >= 0f ? 1 : -1;
        YawVisual = FacingSign;
        YawFlipCooldown = 0f;
        var rawPitch = FacingSign > 0 ? initial : Mathf.Wrap(Mathf.Pi - initial, -Mathf.Pi, Mathf.Pi);
        Pitch = Mathf.Clamp(rawPitch, -0.35f, 0.35f);
        PitchVelocity = 0f;
        Heading = ComposeHeading(FacingSign, Pitch);
        ForwardSpeed = Mathf.Max(stats.Get(StatId.BaseSpeed) * 0.55f, stats.Get(StatId.MinForwardSpeed));
        Stamina = 0.75f + ((float)random.NextDouble() * 0.25f);
        BurstLeft = 0f;
        BurstCooldown = 0f;
        CoastPhase = (float)(random.NextDouble() * Mathf.Tau);
        _shoveLeft = 0f;
        _shoveDuration = 0.18f;
    }

    public void StepTimers(float fdt, StatSheet stats, TankRules rules, bool canRegenStamina, bool highRegen)
    {
        CoastPhase += fdt * 2.2f;
        if (YawFlipCooldown > 0f)
            YawFlipCooldown = Mathf.Max(0f, YawFlipCooldown - fdt);
        if (BurstLeft > 0f)
            BurstLeft = Mathf.Max(0f, BurstLeft - fdt);
        if (BurstCooldown > 0f)
            BurstCooldown = Mathf.Max(0f, BurstCooldown - fdt);

        if (BurstLeft <= 0f && canRegenStamina)
        {
            var regenScale = highRegen ? 1.25f : 0.60f;
            Stamina = Mathf.Min(1f, Stamina + (stats.Get(StatId.StaminaRegenRate) * regenScale * fdt));
        }

        // 平滑推进 3D 水平转身视觉宽度
        var yawTurnRate = BurstLeft > 0f ? rules.YawTurnRateBurst : rules.YawTurnRateNormal;
        YawVisual = Mathf.MoveToward(YawVisual, FacingSign, yawTurnRate * fdt);
    }

    public void ApplyShove(float fdt, FishArena arena)
    {
        if (_shoveLeft <= 0f)
            return;
        var step = Mathf.Min(fdt, _shoveLeft);
        var speed = _shoveSpeed * (_shoveLeft / Mathf.Max(_shoveDuration, 0.01f));
        Position = arena.Clamp(Position + (_shoveDir * speed * step));
        _shoveLeft -= step;
    }

    public void ApplyKnockback(Vector2 from, float knockbackSpeed, float mass, bool isKill, TankRules rules)
    {
        var away = Position - from;
        _shoveDir = away.LengthSquared() > 4f
            ? away.Normalized()
            : -Vector2.Right.Rotated(Heading);
        var kbBoost = isKill ? 1.35f : 1f;
        _shoveSpeed = Mathf.Clamp((knockbackSpeed * kbBoost) / Mathf.Max(mass, 0.1f), 220f, 760f);
        _shoveDuration = isKill ? 0.24f : MathF.Max(rules.ShoveDuration, 0.05f);
        _shoveLeft = _shoveDuration;
    }

    public void ApplyRecoilShove(Vector2 awayDir, float speed, float duration = 0.11f)
    {
        _shoveDir = awayDir.LengthSquared() > 0.0001f ? awayDir.Normalized() : -Vector2.Right.Rotated(Heading);
        _shoveSpeed = speed;
        _shoveDuration = MathF.Max(duration, 0.04f);
        _shoveLeft = _shoveDuration;
    }

    public void ApplyCollisionPush(Vector2 delta, FishArena arena)
    {
        if (delta.LengthSquared() < 0.0001f)
            return;
        Position = arena.Clamp(Position + delta);
    }

    public void Sink(float fdt, FishArena arena)
    {
        Position = new Vector2(Position.X, Mathf.Min(Position.Y + (48f * fdt), arena.Bounds.End.Y - 22f));
    }

    public void SnapYawToFacing()
    {
        YawVisual = FacingSign;
        Heading = ComposeHeading(FacingSign, Pitch);
    }

    public void SetCruiseResumeSpeed(StatSheet stats)
    {
        ForwardSpeed = stats.Get(StatId.MinForwardSpeed) * 0.9f;
    }

    public void EnsureMinForwardSpeed(StatSheet stats)
    {
        ForwardSpeed = Mathf.Max(ForwardSpeed, stats.Get(StatId.MinForwardSpeed));
    }

    /// <summary>完全基于属性表 Radius 与 BodyHalfLength 推导身体前后双圆碰撞包络。</summary>
    public (Vector2 FrontCenter, float FrontRadius, Vector2 RearCenter, float RearRadius) GetCollisionCapsules(StatSheet stats)
    {
        var forward = Vector2.Right.Rotated(Heading);
        var halfLen = stats.Get(StatId.BodyHalfLength);
        var radius = stats.Get(StatId.Radius);
        var front = Position + (forward * (halfLen * (18f / 38f)));
        var rear = Position - (forward * (halfLen * (16f / 38f)));
        return (front, radius * (20f / 22f), rear, radius * (17f / 22f));
    }

    public bool TryStartBurst(float durationScale, bool emergency, StatSheet stats, FishArena? arena)
    {
        if (BurstLeft > 0f)
            return false;
        if (!emergency && BurstCooldown > 0f)
            return false;
        var burstCost = stats.Get(StatId.BurstCost);
        var minStamina = emergency ? 0.18f : burstCost * 0.70f;
        if (Stamina < minStamina)
            return false;

        Stamina = Mathf.Max(0f, Stamina - (burstCost * durationScale * (emergency ? 0.75f : 1f)));
        BurstLeft = stats.Get(StatId.BurstDuration) * durationScale;
        BurstCooldown = 0.30f;
        ForwardSpeed = Mathf.Max(ForwardSpeed, stats.Get(StatId.BaseSpeed) * stats.Get(StatId.BurstSpeedMultiplier) * 0.88f);
        BurstStarts++;
        var tailPos = Position - (Vector2.Right.Rotated(Heading) * stats.Get(StatId.BodyHalfLength) * 0.8f);
        arena?.SpawnBubbles(tailPos, count: 2, spread: 10f);
        return true;
    }

    /// <summary>
    /// 侧视水族箱游动解算：低频水平翻身 + 严格钳位俯仰角 + 投影水平位移（杜绝转身倒退）。
    /// </summary>
    public void SteerSideView(
        Vector2 desiredDir,
        float targetSpeed,
        float fdt,
        FishArena arena,
        CombatFish owner,
        StatSheet stats,
        TankRules rules,
        float maxPitchRad,
        float flipCooldown)
    {
        var wall = arena.WallPush(Position);
        var sep = arena.Separation(owner);
        var intentAndWall = (desiredDir * 1.45f) + (wall * 0.018f);
        var combined = intentAndWall + (sep * 0.007f);
        if (combined.LengthSquared() < 0.0001f)
            combined = new Vector2(FacingSign, 0f);

        var intentNorm = intentAndWall.LengthSquared() > 0.0001f ? intentAndWall.Normalized() : new Vector2(FacingSign, 0f);
        var yawSettled = Mathf.Abs(YawVisual) > 0.94f;
        var wantsOppositeX = (intentNorm.X * FacingSign) < rules.YawFlipDotThreshold;
        if (wantsOppositeX && yawSettled && YawFlipCooldown <= 0f)
        {
            FacingSign = -FacingSign;
            YawFlipCooldown = flipCooldown;
            YawFlipCount++;
            arena.SpawnBubbles(Position - (Vector2.Right.Rotated(Heading) * stats.Get(StatId.BodyHalfLength) * 0.6f), count: 1, spread: 8f);
        }

        var horizontalMag = Mathf.Max(Mathf.Abs(combined.X), 0.55f);
        var rawTargetPitch = Mathf.Atan2(combined.Y, horizontalMag);
        var targetPitch = Mathf.Clamp(rawTargetPitch, -maxPitchRad, maxPitchRad);

        var minForward = stats.Get(StatId.MinForwardSpeed);
        var yawWidth = Mathf.Max(0.20f, Mathf.Abs(YawVisual));
        var turnSlowdown = Mathf.Lerp(0.72f, 1f, yawWidth);
        var wishSpeed = Mathf.Max(targetSpeed * turnSlowdown, minForward);
        var accelRate = wishSpeed > ForwardSpeed ? (BurstLeft > 0f ? 12f : 5.5f) : 3.2f;
        ForwardSpeed = Mathf.Max(
            Mathf.Lerp(ForwardSpeed, wishSpeed, 1f - Mathf.Exp(-accelRate * fdt)),
            minForward);

        var minTurnRadius = stats.Get(StatId.MinTurnRadius);
        var minPitchRate = Mathf.Clamp(minForward / minTurnRadius, 0.62f, 0.85f);
        var maxPitchRate = Mathf.Clamp(ForwardSpeed / minTurnRadius, minPitchRate, BurstLeft > 0f ? 2.4f : 1.75f);
        var pitchDiff = targetPitch - Pitch;
        var pitchStep = Mathf.Clamp(pitchDiff, -maxPitchRate * fdt, maxPitchRate * fdt);
        Pitch = Mathf.Clamp(Pitch + pitchStep, -rules.GlobalMaxPitchRad, rules.GlobalMaxPitchRad);
        PitchVelocity = fdt > 0.0001f ? pitchStep / fdt : 0f;

        var visualSign = YawVisual >= 0f ? 1 : -1;
        Heading = ComposeHeading(visualSign, Pitch);
        MaxAbsPitchObserved = Mathf.Max(MaxAbsPitchObserved, Mathf.Abs(Pitch));

        var moveDir = new Vector2(YawVisual * Mathf.Cos(Pitch), Mathf.Sin(Pitch));
        Position = arena.Clamp(Position + (moveDir * (ForwardSpeed * fdt)));
    }

    /// <summary>悬停静漂：柔和刹停、缓慢放平俯仰、随暗流与浮力轻幅上下起伏。</summary>
    public void StepHover(float fdt, Vector2 waterCurrent, float breathPhase, FishArena arena, TankRules rules)
    {
        ForwardSpeed = Mathf.Lerp(ForwardSpeed, 0f, 1f - Mathf.Exp(-3.8f * fdt));
        var pitchStep = Mathf.Clamp(-Pitch, -rules.HoverPitchLevelRate * fdt, rules.HoverPitchLevelRate * fdt);
        Pitch += pitchStep;
        PitchVelocity = fdt > 0.0001f ? pitchStep / fdt : 0f;
        var visualSign = YawVisual >= 0f ? 1 : -1;
        Heading = ComposeHeading(visualSign, Pitch);

        var bob = new Vector2(0f, Mathf.Sin(breathPhase * 0.9f) * 6.5f);
        var drift = waterCurrent * 0.55f;
        var slide = new Vector2(YawVisual * Mathf.Cos(Pitch), Mathf.Sin(Pitch)) * ForwardSpeed;
        Position = arena.Clamp(Position + ((slide + drift + bob) * fdt));
    }

    /// <summary>动作期间（攻击或硬直）的数据驱动位移与受限俯仰跟踪。</summary>
    public void StepClipMotion(
        float fdt,
        AttackMoveDef? move,
        double progress,
        Vector2? trackTargetPos,
        StatSheet stats,
        TankRules rules,
        FishArena arena)
    {
        PitchVelocity = 0f;

        if (move != null && move.TrackTargetPitch && trackTargetPos.HasValue)
        {
            var to = trackTargetPos.Value - Position;
            if (to.LengthSquared() > 16f)
            {
                var desiredPitch = Mathf.Clamp(Mathf.Atan2(to.Y, Mathf.Max(Mathf.Abs(to.X), 18f)), -rules.ApproachCloseMaxPitchRad, rules.ApproachCloseMaxPitchRad);
                var diff = desiredPitch - Pitch;
                var step = Mathf.Clamp(diff, -0.95f * fdt, 0.95f * fdt);
                Pitch = Mathf.Clamp(Pitch + step, -rules.GlobalMaxPitchRad, rules.GlobalMaxPitchRad);
                PitchVelocity = fdt > 0.0001f ? step / fdt : 0f;
            }
        }

        var visualSign = YawVisual >= 0f ? 1 : -1;
        Heading = ComposeHeading(visualSign, Pitch);

        var minForward = stats.Get(StatId.MinForwardSpeed);
        if (move == null)
        {
            ForwardSpeed = Mathf.Lerp(ForwardSpeed, minForward * 0.85f, 1f - Mathf.Exp(-4f * fdt));
        }
        else if (move.WindupEndProgress > 0d && progress < move.WindupEndProgress)
        {
            ForwardSpeed = move.WindupSpeed;
        }
        else if (move.FixedDashSpeed > 0f && progress < move.SurgeEndProgress)
        {
            ForwardSpeed = move.FixedDashSpeed * stats.Get(StatId.DashSpeedScale);
        }
        else
        {
            var targetSpeed = move.FixedDashSpeed <= 0f && progress < move.SurgeEndProgress
                ? Mathf.Max(minForward * move.SurgeMinSpeedMultiplier, move.SurgeSpeedFloor)
                : minForward * move.RecoveryMinSpeedMultiplier;
            var rate = move.VelocityLerpRate > 0f ? move.VelocityLerpRate : 4f;
            ForwardSpeed = Mathf.Lerp(ForwardSpeed, targetSpeed, 1f - Mathf.Exp(-rate * fdt));
        }

        var moveVec = new Vector2(YawVisual * Mathf.Cos(Pitch), Mathf.Sin(Pitch)) * (ForwardSpeed * fdt);
        Position = arena.Clamp(Position + moveVec);
        MaxAbsPitchObserved = Mathf.Max(MaxAbsPitchObserved, Mathf.Abs(Pitch));
    }
}
