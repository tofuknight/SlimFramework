using Godot;
using SlimFramework.CutoutSkeleton;
using SlimFramework.CutoutSkeletonDemo.Simulation;

namespace SlimFramework.CutoutSkeletonDemo;

/// <summary>
/// 薄 Godot 表现壳：管理 CutoutRig 朝向/剪影宽度、正弦尾频与弯身、下颌呼吸/威慑覆盖、
/// FishFlash 着色器（闪白/伤态/回血）、骨架局部顿帧与震动挤压，以及头顶微缩血条与意图指示灯。
/// 不包含任何战斗规则或 AI 决策逻辑。
/// </summary>
internal sealed class FishPresenter
{
    private readonly ShaderMaterial _flashMaterial;
    private readonly Node2D _statusRoot;
    private readonly Polygon2D _hpFill;
    private readonly Polygon2D _intentPip;
    private readonly Color _baseTint;

    private bool _mirrored;
    private bool _bellyUp;
    private float _flash;
    private float _healFlash;
    private float _fade = 1f;
    private float _hitstopLeft;
    private float _savedSineSpeed = 0.65f;
    private bool _inHitstop;
    private float _shakeLeft;
    private float _shakeMag;
    private float _shakePhase;
    private float _squashLeft;
    private float _squashDuration;
    private Vector2 _squashPeak = Vector2.One;

    public FishPresenter(CutoutRig rig, Node statusParent, Color? depthTint = null)
    {
        Rig = rig;
        _baseTint = depthTint ?? Colors.White;

        _flashMaterial = FishFlash.CreateMaterial();
        foreach (var slot in rig.SlotIds)
            rig.GetSlotNode(slot).Material = _flashMaterial;

        _statusRoot = new Node2D
        {
            Name = $"{rig.Root.Name}_Status",
            ZIndex = 6,
            ProcessMode = Node.ProcessModeEnum.Pausable
        };
        _statusRoot.AddChild(new Polygon2D
        {
            Color = new Color(0.05f, 0.08f, 0.12f, 0.78f),
            Polygon = RectPoly(-14f, -2f, 28f, 4f)
        });
        _hpFill = new Polygon2D
        {
            Color = new Color(0.28f, 0.88f, 0.44f, 0.92f),
            Polygon = RectPoly(-13f, -1.5f, 26f, 3f)
        };
        _statusRoot.AddChild(_hpFill);
        _intentPip = new Polygon2D
        {
            Color = new Color(0.65f, 0.72f, 0.78f, 0.9f),
            Polygon = RectPoly(-20f, -2.5f, 4.5f, 4.5f)
        };
        _statusRoot.AddChild(_intentPip);
        statusParent.AddChild(_statusRoot);
    }

    public CutoutRig Rig { get; }

    public int FlashStarts { get; private set; }

    public float FlashAmount => ReadShaderFloat(FishFlash.Parameter);

    public float InjuryAmount => ReadShaderFloat(FishFlash.InjuryParameter);

    public bool IsCorpseGone => _fade <= 0.001f && !Rig.Root.Visible;

    public void Boot(FishLocomotion locomotion)
    {
        _bellyUp = false;
        _fade = 1f;
        Rig.Root.Modulate = _baseTint;
        Rig.Root.Position = locomotion.Position;
        SyncFacing(locomotion, alive: true);
        Rig.Play(OpenOceanFish.SwimClip);
        Rig.SpineSineSpeedScale = 0.65f;
    }

    public void DisposeOverlay()
    {
        if (GodotObject.IsInstanceValid(_statusRoot))
            _statusRoot.QueueFree();
    }

    public void SyncPosition(Vector2 position) =>
        Rig.Root.Position = position;

    public void SyncFacing(FishLocomotion locomotion, bool alive)
    {
        if (!alive)
        {
            FishFacing.Apply(Rig, locomotion.Heading, _bellyUp, ref _mirrored, 1f);
            return;
        }

        var visualSign = locomotion.YawVisual >= 0f ? 1 : -1;
        var visualHeading = FishLocomotion.ComposeHeading(visualSign, locomotion.Pitch);
        var yawWidth = Mathf.Max(0.20f, Mathf.Abs(locomotion.YawVisual));
        FishFacing.Apply(Rig, visualHeading, _bellyUp, ref _mirrored, yawWidth);
    }

    public void FaceForSmoke(float heading, bool bellyUp)
    {
        _bellyUp = bellyUp;
        FishFacing.Apply(Rig, heading, _bellyUp, ref _mirrored, 1f);
    }

    public void PlayClip(string clipName, bool suspendSpineSine)
    {
        Rig.SetSpineSineEnabled(!suspendSpineSine);
        Rig.Play(clipName, customBlend: 0.06d);
    }

    public void ResumeSwim()
    {
        Rig.SetSpineSineEnabled(true);
        Rig.Play(OpenOceanFish.SwimClip, customBlend: 0.08d);
    }

    public void SetJawOverride(float rotationRadians)
    {
        var jaw = Rig.GetBone(OpenOceanFish.BoneJaw);
        if (GodotObject.IsInstanceValid(jaw))
            jaw.Rotation = rotationRadians;
    }

    public void ClearJawOverride() => SetJawOverride(0f);

    public void StartFlash()
    {
        _flash = FishFlash.Duration;
        FlashStarts++;
        _flashMaterial.SetShaderParameter(FishFlash.Parameter, 1f);
    }

    public void StartHealFlash()
    {
        _healFlash = FishFlash.HealDuration;
        _flashMaterial.SetShaderParameter(FishFlash.HealParameter, 1f);
    }

    public void SetInjuryTint(float injuryRatio) =>
        _flashMaterial.SetShaderParameter(FishFlash.InjuryParameter, injuryRatio);

    public void DecayShaders(float fdt)
    {
        if (_flash > 0f)
        {
            _flash = Mathf.Max(0f, _flash - fdt);
            var amount = _flash > FishFlash.Fade ? 1f : _flash / FishFlash.Fade;
            _flashMaterial.SetShaderParameter(FishFlash.Parameter, amount);
        }

        if (_healFlash > 0f)
        {
            _healFlash = Mathf.Max(0f, _healFlash - fdt);
            _flashMaterial.SetShaderParameter(FishFlash.HealParameter, _healFlash / FishFlash.HealDuration);
        }
    }

    public void TriggerImpactJuice(float hitstopSeconds, float shakeMag, Vector2 squashPeak, float squashDuration)
    {
        _hitstopLeft = Mathf.Max(_hitstopLeft, hitstopSeconds);
        _shakeLeft = Mathf.Max(_shakeLeft, 0.14f + hitstopSeconds);
        _shakeMag = Mathf.Max(_shakeMag, shakeMag);
        TriggerSquash(squashPeak, squashDuration);
    }

    public void TriggerSquash(Vector2 peak, float duration)
    {
        _squashPeak = peak;
        _squashDuration = Mathf.Max(duration, 0.05f);
        _squashLeft = _squashDuration;
    }

    /// <summary>推进局部顿帧；顿帧期间同步冻结片段播放与正弦尾摆，返回 true 跳过运动与 AI 步进。</summary>
    public bool StepHitstop(float fdt)
    {
        if (_hitstopLeft > 0f)
        {
            if (!_inHitstop)
            {
                _inHitstop = true;
                _savedSineSpeed = Rig.SpineSineSpeedScale;
                Rig.SpineSineSpeedScale = 0f;
            }

            _hitstopLeft = Mathf.Max(0f, _hitstopLeft - fdt);
            Rig.Player.SpeedScale = _hitstopLeft > 0f ? 0f : 1f;
            if (_hitstopLeft <= 0f)
            {
                _inHitstop = false;
                Rig.SpineSineSpeedScale = _savedSineSpeed;
            }

            StepImpactVisuals(fdt);
            return true;
        }

        if (_inHitstop)
        {
            _inHitstop = false;
            Rig.SpineSineSpeedScale = _savedSineSpeed;
        }

        if (Rig.Player.SpeedScale < 0.99f)
            Rig.Player.SpeedScale = 1f;
        return false;
    }

    public void StepImpactVisuals(float fdt)
    {
        if (!GodotObject.IsInstanceValid(Rig.Skeleton))
            return;

        if (_shakeLeft > 0f)
        {
            _shakeLeft = Mathf.Max(0f, _shakeLeft - fdt);
            _shakePhase += fdt * 78f;
            var decay = Mathf.Clamp(_shakeLeft / 0.16f, 0f, 1f);
            var mag = _shakeMag * decay;
            Rig.Skeleton.Position = new Vector2(Mathf.Sin(_shakePhase) * mag, Mathf.Cos(_shakePhase * 1.37f) * mag * 0.7f);
            if (_shakeLeft <= 0f)
            {
                _shakeMag = 0f;
                Rig.Skeleton.Position = Vector2.Zero;
            }
        }

        if (_squashLeft > 0f)
        {
            _squashLeft = Mathf.Max(0f, _squashLeft - fdt);
            var u = 1f - (_squashLeft / Mathf.Max(_squashDuration, 0.01f));
            var spring = Mathf.Exp(-4.5f * u) * Mathf.Cos(u * Mathf.Pi * 1.5f);
            Rig.Skeleton.Scale = Vector2.One + ((_squashPeak - Vector2.One) * spring);
            if (_squashLeft <= 0f)
                Rig.Skeleton.Scale = Vector2.One;
        }
    }

    public void UpdateTailCadence(float fdt, FishLocomotion locomotion, BehaviorKind behavior, StatSheet stats)
    {
        var baseSpeed = Mathf.Max(stats.GetStatic(StatId.BaseSpeed), 1f);
        var speedRatio = locomotion.ForwardSpeed / baseSpeed;
        var desiredScale = behavior == BehaviorKind.Hover
            ? 0.28f
            : behavior == BehaviorKind.ThreatDisplay
                ? 1.50f
                : locomotion.IsBursting
                    ? Mathf.Clamp(1.85f + (speedRatio * 0.35f), 2.0f, 2.75f)
                    : locomotion.IsYawTurning
                        ? 1.75f
                        : Mathf.Clamp(0.35f + (speedRatio * 0.75f), 0.45f, 1.55f);
        var blend = 1f - Mathf.Exp(-8f * fdt);
        Rig.SpineSineSpeedScale = Mathf.Lerp(Rig.SpineSineSpeedScale, desiredScale, blend);

        var desiredBend = Mathf.Clamp(locomotion.PitchVelocity * 0.036f, -0.065f, 0.065f);
        Rig.SpineSineBendBias = Mathf.Lerp(Rig.SpineSineBendBias, desiredBend, 1f - Mathf.Exp(-7f * fdt));
    }

    public void EnterKnockoutVisuals(FishLocomotion locomotion, bool silent)
    {
        ClearJawOverride();
        Rig.SetSpineSineEnabled(false);
        Rig.Player.Stop();
        _bellyUp = true;
        if (silent)
            FishFacing.Apply(Rig, Rig.Root.Rotation, _bellyUp, ref _mirrored, 1f);
        else
            SyncFacing(locomotion, alive: false);
    }

    public void StepCorpseFade(float fdt, Vector2 position)
    {
        Rig.Root.Position = position;
        _fade = Mathf.MoveToward(_fade, 0f, fdt * 0.55f);
        Rig.Root.Modulate = new Color(0.72f, 0.8f, 0.88f, _fade);
        Rig.Root.Visible = _fade > 0.02f;
    }

    public void ResetFadeForSmoke()
    {
        _hitstopLeft = 0f;
        _inHitstop = false;
        Rig.Player.SpeedScale = 1f;
        Rig.Root.Visible = true;
        _fade = 1f;
        Rig.Root.Modulate = Colors.White;
    }

    public void SyncStatusOverlay(
        Vector2 position,
        float radius,
        bool alive,
        float hp,
        float maxHp,
        BehaviorKind behavior,
        bool dealsDamage,
        bool isRecoiling,
        bool isEating,
        bool isPassive)
    {
        if (!GodotObject.IsInstanceValid(_statusRoot))
            return;
        _statusRoot.Visible = alive;
        if (!alive)
            return;

        _statusRoot.Position = position + new Vector2(0f, -(radius + 16f));
        var ratio = Mathf.Clamp(hp / Mathf.Max(maxHp, 1f), 0f, 1f);
        _hpFill.Scale = new Vector2(ratio, 1f);
        _hpFill.Position = new Vector2(-13f * (1f - ratio), 0f);
        _hpFill.Color = ratio > 0.55f
            ? new Color(0.28f, 0.88f, 0.44f, 0.92f)
            : ratio > 0.28f
                ? new Color(0.95f, 0.74f, 0.22f, 0.92f)
                : new Color(0.95f, 0.24f, 0.24f, 0.95f);

        _intentPip.Color = dealsDamage || behavior == BehaviorKind.Hunt
            ? new Color(0.95f, 0.25f, 0.25f, 0.95f)
            : isRecoiling
                ? new Color(0.98f, 0.58f, 0.16f, 0.95f)
                : isEating
                    ? new Color(0.32f, 0.96f, 0.52f, 0.95f)
                    : behavior switch
                    {
                        BehaviorKind.ThreatDisplay => new Color(0.86f, 0.34f, 0.96f, 0.95f),
                        BehaviorKind.Disengage => new Color(0.95f, 0.78f, 0.28f, 0.90f),
                        BehaviorKind.Retaliate => new Color(0.98f, 0.58f, 0.16f, 0.95f),
                        BehaviorKind.Flee => new Color(0.32f, 0.82f, 0.98f, 0.95f),
                        BehaviorKind.Forage => new Color(0.32f, 0.96f, 0.52f, 0.95f),
                        BehaviorKind.Hover => new Color(0.70f, 0.88f, 0.96f, 0.75f),
                        _ => isPassive
                            ? new Color(0.55f, 0.78f, 0.90f, 0.85f)
                            : new Color(0.75f, 0.75f, 0.75f, 0.75f)
                    };
    }

    private float ReadShaderFloat(string parameter)
    {
        var value = _flashMaterial.GetShaderParameter(parameter);
        return value.VariantType == Variant.Type.Nil ? 0f : value.AsSingle();
    }

    private static Vector2[] RectPoly(float x, float y, float w, float h) =>
    [
        new(x, y),
        new(x + w, y),
        new(x + w, y + h),
        new(x, y + h)
    ];
}
