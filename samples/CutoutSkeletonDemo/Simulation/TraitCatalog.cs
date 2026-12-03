namespace SlimFramework.CutoutSkeletonDemo.Simulation;

/// <summary>
/// 单条特征变异的纯数据定义：名称、抽取权重与属性修饰器列表。
/// 新增特征只需在此表补一行，不需要在形态、攻击或 AI 代码里加任何 if 分支。
/// </summary>
internal sealed class TraitDef
{
    public required FishTrait Id { get; init; }

    public required string Label { get; init; }

    public float RollChance { get; init; }

    public required IReadOnlyList<StatModifier> Modifiers { get; init; }
}

/// <summary>特征变异数据表。</summary>
internal sealed class TraitCatalog
{
    private readonly Dictionary<FishTrait, TraitDef> _byId;
    private readonly IReadOnlyList<TraitDef> _rollable;

    public static TraitCatalog Default { get; } = CreateDefault();

    public TraitCatalog(IEnumerable<TraitDef> definitions)
    {
        _byId = new Dictionary<FishTrait, TraitDef>();
        var rollable = new List<TraitDef>();
        foreach (var def in definitions)
        {
            _byId[def.Id] = def;
            if (def.RollChance > 0f)
                rollable.Add(def);
        }

        _rollable = rollable;
    }

    public TraitDef Get(FishTrait trait) =>
        _byId.TryGetValue(trait, out var def) ? def : _byId[FishTrait.None];

    public FishTrait RollRandom(Random random)
    {
        var roll = (float)random.NextDouble();
        var cursor = 0f;
        for (var i = 0; i < _rollable.Count; i++)
        {
            cursor += _rollable[i].RollChance;
            if (roll < cursor)
                return _rollable[i].Id;
        }

        return FishTrait.None;
    }

    private static TraitCatalog CreateDefault() => new(
    [
        new TraitDef
        {
            Id = FishTrait.None,
            Label = "原生",
            RollChance = 0f,
            Modifiers = Array.Empty<StatModifier>()
        },
        new TraitDef
        {
            Id = FishTrait.RazorJaw,
            Label = "利齿",
            RollChance = 0.10f,
            Modifiers =
            [
                StatModifier.Mul(StatId.BiteDamage, 1.35f, "trait:RazorJaw"),
                StatModifier.Mul(StatId.BitePreference, 1.43f, "trait:RazorJaw"),
                StatModifier.Add(StatId.HuntScoreBonus, 8f, "trait:RazorJaw"),
                StatModifier.Add(StatId.JawScaleX, 0.22f, "trait:RazorJaw"),
                StatModifier.Add(StatId.JawScaleY, 0.20f, "trait:RazorJaw")
            ]
        },
        new TraitDef
        {
            Id = FishTrait.ArmoredRam,
            Label = "重角",
            RollChance = 0.10f,
            Modifiers =
            [
                StatModifier.Mul(StatId.Mass, 1.25f, "trait:ArmoredRam"),
                StatModifier.Mul(StatId.LungeDamage, 1.25f, "trait:ArmoredRam"),
                StatModifier.Mul(StatId.LungePreference, 1.75f, "trait:ArmoredRam"),
                StatModifier.Add(StatId.LungeSuperArmor, 1f, "trait:ArmoredRam"),
                StatModifier.Add(StatId.BodyThickness, 0.14f, "trait:ArmoredRam"),
                StatModifier.Add(StatId.HeadScaleX, 0.08f, "trait:ArmoredRam")
            ]
        },
        new TraitDef
        {
            Id = FishTrait.WhipTail,
            Label = "鞭尾",
            RollChance = 0.10f,
            Modifiers =
            [
                StatModifier.Mul(StatId.TailSwipeDamage, 1.25f, "trait:WhipTail"),
                StatModifier.Add(StatId.TailSwipeReach, 12f, "trait:WhipTail"),
                StatModifier.Mul(StatId.TailSwipePreference, 2.50f, "trait:WhipTail"),
                StatModifier.Add(StatId.TailScale, 0.24f, "trait:WhipTail")
            ]
        },
        new TraitDef
        {
            Id = FishTrait.Scavenger,
            Label = "食腐",
            RollChance = 0.10f,
            Modifiers =
            [
                StatModifier.Add(StatId.ForageRange, 170f, "trait:Scavenger"),
                StatModifier.Add(StatId.MeatSeekInjuryThreshold, -1f, "trait:Scavenger"),
                StatModifier.Add(StatId.FinScale, 0.14f, "trait:Scavenger")
            ]
        }
    ]);
}
