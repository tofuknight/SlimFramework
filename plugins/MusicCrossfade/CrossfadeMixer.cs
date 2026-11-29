namespace SlimFramework.MusicCrossfade;

internal readonly record struct CrossfadeStepResult(bool Changed, bool OutgoingFinished);

/// <summary>
/// 纯 C# 交叉淡化曲线状态机（无 Godot 依赖）。
/// 采用等功率曲线（sin / cos），避免交叉中点响度塌陷；中途打断时从当前增益继续淡出，避免音量跳变。
/// </summary>
internal sealed class CrossfadeMixer
{
    public const float SilentDb = -80f;

    private float _duration;
    private float _elapsed;
    private float _outgoingStartGain;
    private bool _hasActive;
    private bool _hasOutgoing;

    public float ActiveGain { get; private set; }

    public float OutgoingGain { get; private set; }

    public bool HasActive => _hasActive;

    public bool HasOutgoing => _hasOutgoing;

    public bool IsTransitioning { get; private set; }

    /// <summary>启动切歌过渡。返回是否存在需要继续淡出的旧轨。</summary>
    public bool StartCrossfade(float durationSeconds, bool keepCurrentAsOutgoing)
    {
        ValidateDuration(durationSeconds);

        var outgoingStart = keepCurrentAsOutgoing && _hasActive ? ActiveGain : 0f;
        if (durationSeconds <= 0f)
        {
            _hasActive = true;
            _hasOutgoing = false;
            _duration = 0f;
            _elapsed = 0f;
            _outgoingStartGain = 0f;
            ActiveGain = 1f;
            OutgoingGain = 0f;
            IsTransitioning = false;
            return false;
        }

        _hasActive = true;
        _hasOutgoing = outgoingStart > 0f;
        _duration = durationSeconds;
        _elapsed = 0f;
        _outgoingStartGain = outgoingStart;
        ActiveGain = 0f;
        OutgoingGain = outgoingStart;
        IsTransitioning = true;
        return _hasOutgoing;
    }

    /// <summary>启动纯淡出。返回是否进入持续淡出阶段。</summary>
    public bool StartFadeOut(float durationSeconds)
    {
        ValidateDuration(durationSeconds);

        if (!_hasActive && !_hasOutgoing)
        {
            Reset();
            return false;
        }

        var outgoingStart = _hasActive ? ActiveGain : OutgoingGain;
        if (durationSeconds <= 0f || outgoingStart <= 0f)
        {
            Reset();
            return false;
        }

        _hasActive = false;
        _hasOutgoing = true;
        _duration = durationSeconds;
        _elapsed = 0f;
        _outgoingStartGain = outgoingStart;
        ActiveGain = 0f;
        OutgoingGain = outgoingStart;
        IsTransitioning = true;
        return true;
    }

    public CrossfadeStepResult Step(double deltaSeconds)
    {
        if (!IsTransitioning)
            return new CrossfadeStepResult(false, false);

        if (deltaSeconds <= 0d || double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds))
            return new CrossfadeStepResult(false, false);

        _elapsed += (float)deltaSeconds;
        if (_elapsed >= _duration)
        {
            var outgoingFinished = _hasOutgoing;
            _elapsed = _duration;
            _hasOutgoing = false;
            _outgoingStartGain = 0f;
            ActiveGain = _hasActive ? 1f : 0f;
            OutgoingGain = 0f;
            IsTransitioning = false;
            return new CrossfadeStepResult(true, outgoingFinished);
        }

        var t = Math.Clamp(_elapsed / _duration, 0f, 1f);
        var angle = t * (MathF.PI * 0.5f);
        ActiveGain = _hasActive ? MathF.Sin(angle) : 0f;
        OutgoingGain = _hasOutgoing ? _outgoingStartGain * MathF.Cos(angle) : 0f;
        return new CrossfadeStepResult(true, false);
    }

    public void Reset()
    {
        _duration = 0f;
        _elapsed = 0f;
        _outgoingStartGain = 0f;
        _hasActive = false;
        _hasOutgoing = false;
        ActiveGain = 0f;
        OutgoingGain = 0f;
        IsTransitioning = false;
    }

    public static float LinearGainToDb(float linear)
    {
        if (linear <= 0.0001f)
            return SilentDb;
        return 20f * MathF.Log10(Math.Clamp(linear, 0.0001f, 1f));
    }

    public static void ValidateDuration(float durationSeconds)
    {
        if (float.IsNaN(durationSeconds) || float.IsInfinity(durationSeconds) || durationSeconds < 0f)
            throw new ArgumentOutOfRangeException(nameof(durationSeconds), durationSeconds, "淡化时长必须为非负有限数。");
    }
}
