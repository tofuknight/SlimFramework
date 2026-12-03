namespace SlimFramework.CutoutSkeletonDemo.Simulation;

/// <summary>
/// 统一属性标识：生理、形态、感官、行为倾向与战斗招式全部经由属性表求值。
/// </summary>
internal enum StatId
{
    // --- 生理与运动 ---
    MaxHp,
    Mass,
    Radius,
    BodyHalfLength,
    BaseSpeed,
    DashSpeedScale,
    MinForwardSpeed,
    MinTurnRadius,
    BurstSpeedMultiplier,
    BurstDuration,
    BurstCost,
    StaminaRegenRate,

    // --- 剪影形态（供 CleanerFish.ApplyGeneMorphology 直接读取） ---
    UniformScale,
    BodyThickness,
    HeadScaleX,
    JawScaleX,
    JawScaleY,
    TailScale,
    FinScale,

    // --- 感官与行为参数 ---
    Aggression,
    PreferredDepth,
    ForageRange,
    MeatSeekInjuryThreshold,
    HoverAffinity,
    ThreatAffinity,
    HuntScoreBonus,

    // --- 战斗数值与招式倾向 ---
    BiteDamage,
    BiteReach,
    BitePreference,
    LungeDamage,
    LungeHitReach,
    LungeTriggerRange,
    LungePreference,
    LungeSuperArmor,
    TailSwipeDamage,
    TailSwipeReach,
    TailSwipePreference,
    TailKnockbackScale,

    Count
}

internal enum StatModOp
{
    Add,
    Multiply
}

/// <summary>
/// 单条属性修饰器。最终求值公式：Clamp((Base + SumAdd) * ProdMul, Min, Max)。
/// </summary>
internal readonly record struct StatModifier(StatId Stat, StatModOp Op, float Value, string Source = "")
{
    public static StatModifier Add(StatId stat, float value, string source = "") =>
        new(stat, StatModOp.Add, value, source);

    public static StatModifier Mul(StatId stat, float value, string source = "") =>
        new(stat, StatModOp.Multiply, value, source);
}

/// <summary>
/// 单条鱼的属性表：融合基因基础值、永久特征修饰（Trait）与动态环境/伤势修饰，
/// 并做脏标记缓存，保证每帧查询 O(1) 且零 GC 分配。
/// </summary>
internal sealed class StatSheet
{
    private const int StatCount = (int)StatId.Count;

    private readonly float[] _baseValues = new float[StatCount];
    private readonly float[] _minBounds = new float[StatCount];
    private readonly float[] _maxBounds = new float[StatCount];
    private readonly float[] _staticCache = new float[StatCount];
    private readonly float[] _effectiveCache = new float[StatCount];
    private readonly List<StatModifier> _permanent = new();
    private readonly List<StatModifier> _dynamic = new();
    private bool _staticDirty = true;
    private bool _effectiveDirty = true;

    public StatSheet()
    {
        for (var i = 0; i < StatCount; i++)
        {
            _minBounds[i] = float.NegativeInfinity;
            _maxBounds[i] = float.PositiveInfinity;
        }
    }

    public void SetBase(StatId stat, float value, float min = float.NegativeInfinity, float max = float.PositiveInfinity)
    {
        ValidateStat(stat);
        if (min > max)
            throw new ArgumentOutOfRangeException(nameof(min), $"属性 {stat} 下界 {min} 大于上界 {max}。");
        if (!float.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value), $"属性 {stat} 基础值非法：{value}。");

        var idx = (int)stat;
        _baseValues[idx] = value;
        _minBounds[idx] = min;
        _maxBounds[idx] = max;
        _staticDirty = true;
        _effectiveDirty = true;
    }

    public void AddPermanent(StatModifier modifier)
    {
        ValidateStat(modifier.Stat);
        if (!float.IsFinite(modifier.Value))
            return;
        _permanent.Add(modifier);
        _staticDirty = true;
        _effectiveDirty = true;
    }

    public void AddPermanentRange(IEnumerable<StatModifier> modifiers)
    {
        foreach (var mod in modifiers)
        {
            ValidateStat(mod.Stat);
            if (float.IsFinite(mod.Value))
                _permanent.Add(mod);
        }

        _staticDirty = true;
        _effectiveDirty = true;
    }

    /// <summary>
    /// 按 (source, stat) 唯一键原地更新动态修饰器，防止同来源切换操作符时残留双份条目。
    /// </summary>
    public void SetDynamic(string source, StatId stat, StatModOp op, float value)
    {
        ValidateStat(stat);
        if (!float.IsFinite(value))
            return;

        for (var i = 0; i < _dynamic.Count; i++)
        {
            var existing = _dynamic[i];
            if (existing.Stat == stat && string.Equals(existing.Source, source, StringComparison.Ordinal))
            {
                if (existing.Op == op && MathF.Abs(existing.Value - value) < 0.0005f)
                    return;
                _dynamic[i] = new StatModifier(stat, op, value, source);
                _effectiveDirty = true;
                return;
            }
        }

        _dynamic.Add(new StatModifier(stat, op, value, source));
        _effectiveDirty = true;
    }

    public void ClearDynamic(string source)
    {
        var removed = false;
        for (var i = _dynamic.Count - 1; i >= 0; i--)
        {
            if (string.Equals(_dynamic[i].Source, source, StringComparison.Ordinal))
            {
                _dynamic.RemoveAt(i);
                removed = true;
            }
        }

        if (removed)
            _effectiveDirty = true;
    }

    public float GetBase(StatId stat)
    {
        ValidateStat(stat);
        return _baseValues[(int)stat];
    }

    /// <summary>基础值 + 永久特征修饰（不含伤势/局部血腥等瞬时动态修饰）。</summary>
    public float GetStatic(StatId stat)
    {
        ValidateStat(stat);
        if (_staticDirty)
            RecomputeStatic();
        return _staticCache[(int)stat];
    }

    /// <summary>完整即时值（基础 + 永久特征 + 动态环境/状态修饰）。</summary>
    public float Get(StatId stat)
    {
        ValidateStat(stat);
        if (_effectiveDirty)
            RecomputeEffective();
        return _effectiveCache[(int)stat];
    }

    private static void ValidateStat(StatId stat)
    {
        if ((uint)stat >= StatCount)
            throw new ArgumentOutOfRangeException(nameof(stat), $"无效的 StatId：{stat}。");
    }

    private void RecomputeStatic()
    {
        EvaluateInto(_staticCache, includeDynamic: false);
        _staticDirty = false;
    }

    private void RecomputeEffective()
    {
        EvaluateInto(_effectiveCache, includeDynamic: true);
        _effectiveDirty = false;
    }

    private void EvaluateInto(float[] target, bool includeDynamic)
    {
        Span<float> add = stackalloc float[StatCount];
        Span<float> mul = stackalloc float[StatCount];
        for (var i = 0; i < StatCount; i++)
        {
            add[i] = 0f;
            mul[i] = 1f;
        }

        for (var i = 0; i < _permanent.Count; i++)
            Accumulate(_permanent[i], add, mul);

        if (includeDynamic)
        {
            for (var i = 0; i < _dynamic.Count; i++)
                Accumulate(_dynamic[i], add, mul);
        }

        for (var i = 0; i < StatCount; i++)
        {
            var raw = (_baseValues[i] + add[i]) * mul[i];
            target[i] = Math.Clamp(raw, _minBounds[i], _maxBounds[i]);
        }
    }

    private static void Accumulate(StatModifier mod, Span<float> add, Span<float> mul)
    {
        var idx = (int)mod.Stat;
        if (mod.Op == StatModOp.Add)
            add[idx] += mod.Value;
        else
            mul[idx] *= mod.Value;
    }
}
