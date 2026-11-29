namespace SlimFramework.SceneTransition;

public enum TransitionPhase
{
    Idle,
    FadingOut,
    PendingSwitch,
    Switching,
    FadingIn,
}

internal readonly record struct TransitionStepResult(bool AlphaChanged, bool ReadyToSwitch, bool Completed);

/// <summary>
/// 纯 C# 场景过渡状态机（无 Godot 依赖）。
/// 管理防重入、淡出 → 触发切场 → 等待新场景就位 → 淡入的阶段推进与遮罩不透明度计算。
/// </summary>
internal sealed class TransitionStepper
{
    private float _fadeOutDuration;
    private float _fadeInDuration;
    private float _elapsed;

    public TransitionPhase Phase { get; private set; } = TransitionPhase.Idle;

    public bool IsTransitioning => Phase != TransitionPhase.Idle;

    public float Alpha { get; private set; }

    /// <summary>开始一次过渡。返回是否应当立即发起切场景（当淡出时长为 0 时）。</summary>
    public bool Start(float fadeOutSeconds, float fadeInSeconds)
    {
        ValidateDuration(fadeOutSeconds, nameof(fadeOutSeconds));
        ValidateDuration(fadeInSeconds, nameof(fadeInSeconds));
        if (IsTransitioning)
            throw new InvalidOperationException("场景切换正在进行中，不能重复发起切换。");

        _fadeOutDuration = fadeOutSeconds;
        _fadeInDuration = fadeInSeconds;
        _elapsed = 0f;

        if (fadeOutSeconds <= 0f)
        {
            Phase = TransitionPhase.PendingSwitch;
            Alpha = fadeInSeconds > 0f ? 1f : 0f;
            return true;
        }

        Phase = TransitionPhase.FadingOut;
        Alpha = 0f;
        return false;
    }

    public TransitionStepResult Step(double deltaSeconds)
    {
        if (Phase != TransitionPhase.FadingOut && Phase != TransitionPhase.FadingIn)
            return new TransitionStepResult(false, false, false);
        if (!double.IsFinite(deltaSeconds) || deltaSeconds <= 0d)
            return new TransitionStepResult(false, false, false);

        _elapsed += (float)deltaSeconds;

        if (Phase == TransitionPhase.FadingOut)
        {
            if (_elapsed >= _fadeOutDuration)
            {
                Alpha = 1f;
                Phase = TransitionPhase.PendingSwitch;
                return new TransitionStepResult(true, true, false);
            }

            Alpha = Math.Clamp(_elapsed / _fadeOutDuration, 0f, 1f);
            return new TransitionStepResult(true, false, false);
        }

        // FadingIn
        if (_elapsed >= _fadeInDuration)
        {
            Alpha = 0f;
            Phase = TransitionPhase.Idle;
            return new TransitionStepResult(true, false, true);
        }

        Alpha = 1f - Math.Clamp(_elapsed / _fadeInDuration, 0f, 1f);
        return new TransitionStepResult(true, false, false);
    }

    /// <summary>已调用引擎切场 API，等待延迟换场完成。</summary>
    public void BeginSwitch()
    {
        if (Phase != TransitionPhase.PendingSwitch)
            throw new InvalidOperationException($"当前阶段 {Phase} 不能调用 BeginSwitch。");

        Phase = TransitionPhase.Switching;
    }

    /// <summary>新场景真正进树就位后调用。返回是否立即结束整个过渡（当淡入时长为 0 时）。</summary>
    public bool MarkSwitched()
    {
        if (Phase != TransitionPhase.Switching)
            throw new InvalidOperationException($"当前阶段 {Phase} 不能调用 MarkSwitched。");

        _elapsed = 0f;
        if (_fadeInDuration <= 0f)
        {
            Alpha = 0f;
            Phase = TransitionPhase.Idle;
            return true;
        }

        Alpha = 1f;
        Phase = TransitionPhase.FadingIn;
        return false;
    }

    public void Reset()
    {
        Phase = TransitionPhase.Idle;
        Alpha = 0f;
        _fadeOutDuration = 0f;
        _fadeInDuration = 0f;
        _elapsed = 0f;
    }

    public static void ValidateDuration(float seconds, string paramName)
    {
        if (!float.IsFinite(seconds) || seconds < 0f)
            throw new ArgumentOutOfRangeException(paramName, seconds, "过渡时长必须为非负有限数。");
    }
}
