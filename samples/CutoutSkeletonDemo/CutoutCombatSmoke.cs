using Godot;
using SlimFramework.CutoutSkeleton;
using SlimFramework.CutoutSkeletonDemo.Simulation;

namespace SlimFramework.CutoutSkeletonDemo;

/// <summary>
/// 无头时快进同一套效用生态状态机，核对八条清洁鱼、数据驱动管线、共用片段和全套战斗/生态不变量。
/// 编辑器里不快进，三种出手都出现后打印通过行，场景继续跑。
/// </summary>
internal static class CutoutCombatSmoke
{
    public const string OkLine = "SlimFramework cutout combat sample smoke OK";

    private static readonly string[] ClipNames =
    [
        OpenOceanFish.SwimClip,
        OpenOceanFish.BiteClip,
        OpenOceanFish.LungeClip,
        OpenOceanFish.TailSwipeClip,
        OpenOceanFish.RecoilClip
    ];

    public static bool ShouldFastForward() => ShouldQuitAfterSmoke();

    public static bool AttacksSatisfied(FishArena arena) =>
        arena.VerifiedBite > 0 && arena.VerifiedLunge > 0 && arena.VerifiedTail > 0;

    public static void AssertSpawned(FishArena arena)
    {
        var expectedCount = arena.Rules.FishCount;
        Expect(arena.Fish.Count == expectedCount, $"鱼的数量是 {arena.Fish.Count}，应当是 {expectedCount}。");
        Expect(arena.LivingCount == expectedCount, $"开场存活数是 {arena.LivingCount}。");
        var cleaners = 0;
        var minRootScale = float.PositiveInfinity;
        var maxRootScale = float.NegativeInfinity;
        var minTailScale = float.PositiveInfinity;
        var maxTailScale = float.NegativeInfinity;
        var minJawScale = float.PositiveInfinity;
        var maxJawScale = float.NegativeInfinity;
        foreach (var fish in arena.Fish)
        {
            Expect(fish.Rig.BoneCount == 9, $"骨骼数是 {fish.Rig.BoneCount}。");
            Expect(fish.Species == CleanerFish.SpeciesName, $"对战里出现了非清洁鱼：{fish.Species}。");
            Expect(fish.Rig.SlotIds.Count == OpenOceanFish.SlotIds.Length + 1, "清洁鱼槽位数不对。");
            var body = fish.Rig.GetSkinnedSlot(OpenOceanFish.SlotBody);
            Expect(body.GetParent() == fish.Rig.Skeleton, "身体没有挂在骨架上。");
            Expect(body.GetBoneCount() == 4, "身体没有绑上脊柱。");
            Expect(FishFacing.IsBellyDown(fish.Rig), "开场就有鱼肚皮朝上。");

            cleaners++;
            var head = fish.Rig.GetSlotTexture(OpenOceanFish.SlotHead);
            Expect(head != null && head.GetWidth() == 22, "对战里的清洁鱼不是 60×32 的头。");
            var expectedScale = fish.Stats.Get(StatId.UniformScale);
            Expect(Mathf.IsEqualApprox(fish.Rig.Root.Scale.X, expectedScale),
                $"清洁鱼体型缩放 {fish.Rig.Root.Scale.X} 未按属性表 {expectedScale} 设置。");
            Expect(fish.Rig.GetSlotNode(OpenOceanFish.SlotHead).TextureFilter == CanvasItem.TextureFilterEnum.Nearest, "清洁鱼没有用最近邻过滤。");
            Expect(fish.Rig.GetSlotNode(CleanerFish.SlotAnal).GetParent() == fish.Rig.GetBone(OpenOceanFish.BoneSpineTail), "对战里的清洁鱼臀鳍没有跟着尾段。");
            Expect(fish.Rig.GetSlotNode(CleanerFish.SlotFinlet).GetParent() == fish.Rig.GetBone(OpenOceanFish.BoneSpineTail), "对战里的小后背鳍没有跟着尾段。");

            minRootScale = Mathf.Min(minRootScale, fish.Rig.Root.Scale.X);
            maxRootScale = Mathf.Max(maxRootScale, fish.Rig.Root.Scale.X);
            var tailScale = fish.Rig.GetSlot(OpenOceanFish.SlotTail).Scale.X;
            minTailScale = Mathf.Min(minTailScale, tailScale);
            maxTailScale = Mathf.Max(maxTailScale, tailScale);
            var jawScale = fish.Rig.GetSlot(OpenOceanFish.SlotJaw).Scale.X;
            minJawScale = Mathf.Min(minJawScale, jawScale);
            maxJawScale = Mathf.Max(maxJawScale, jawScale);
        }

        Expect(cleaners == expectedCount, $"清洁鱼有 {cleaners} 条，应当全部 {expectedCount} 条都是清洁鱼。");
        Expect(maxRootScale - minRootScale > 0.35f, $"体型基因差异太小：{minRootScale:0.00}..{maxRootScale:0.00}。");
        Expect(maxTailScale - minTailScale > 0.15f, $"尾鳍基因尺寸差异太小：{minTailScale:0.00}..{maxTailScale:0.00}。");
        Expect(maxJawScale - minJawScale > 0.15f, $"下颌基因尺寸差异太小：{minJawScale:0.00}..{maxJawScale:0.00}。");
    }

    public static void AssertShared(FishArena arena, bool swapSlot = true)
    {
        Expect(arena.Fish.Count == arena.Rules.FishCount, $"鱼的数量是 {arena.Fish.Count}，应当是 {arena.Rules.FishCount}。");
        foreach (var name in ClipNames)
        {
            var shared = arena.Clips.Get(name);
            Expect(GodotObject.IsInstanceValid(shared), $"片段 {name} 无效。");
            foreach (var fish in arena.Fish)
                Expect(fish.Rig.GetClip(name) == shared, $"鱼没有共用片段 {name}。");
        }

        if (!swapSlot)
            return;

        var sample = arena.Fish[4];
        var listed = sample.Rig.Player.GetAnimationList().Length;
        var previous = sample.Rig.GetSlotTexture(OpenOceanFish.SlotBody);
        var replacement = arena.Parts.Get(OpenOceanFish.SlotBody, (sample.BodyTier + 1) % PlaceholderCutouts.TierCount);
        sample.Rig.SetSlotTexture(OpenOceanFish.SlotBody, replacement);
        Expect(sample.Rig.GetSlotTexture(OpenOceanFish.SlotBody) == replacement, "抽查换装没有换上贴图。");
        Expect(sample.Rig.Player.GetAnimationList().Length == listed, "换装改了片段数量。");
        foreach (var name in ClipNames)
            Expect(sample.Rig.GetClip(name) == arena.Clips.Get(name), $"换装换成了另一段 {name}。");
        sample.Rig.SetSlotTexture(OpenOceanFish.SlotBody, previous);
    }

    public static void Run(FishArena arena, Node host)
    {
        AssertDataPipeline(arena);
        AssertSpawned(arena);
        AssertShared(arena);
        ProbeFacing(arena.Fish[0]);
        var simTicks = 0;
        for (var i = 0; i < 1800; i++)
        {
            arena.App.TickFrame(1.0 / 60.0);
            arena.Step(1.0 / 60.0);
            simTicks = i + 1;
            if (AttacksSatisfied(arena)
                && arena.SawWave
                && arena.FlashStarts >= 1
                && arena.SawBrightFlash
                && arena.SawInjuryTint
                && arena.PeakPollution >= 0.15f
                && arena.MeatSpawned >= 1
                && arena.MeatConsumed >= 1
                && HasPassiveReaction(arena))
                break;
        }

        if (!AttacksSatisfied(arena))
        {
            throw new InvalidOperationException(
                $"对战没有打全出手：咬合 {arena.BitePlays}/{arena.VerifiedBite}，冲刺 {arena.LungePlays}/{arena.VerifiedLunge}，甩尾 {arena.TailPlays}/{arena.VerifiedTail}。");
        }

        Expect(!arena.SawBellyUpAlive, "对战里有活鱼肚皮朝上。");
        Expect(arena.SawWave, "脊柱没有弯出身体的波。");
        Expect(arena.FlashStarts >= 1 && arena.SawBrightFlash, $"没有看到受击闪白（{arena.FlashStarts}）。");
        Expect(arena.SawInjuryTint, "受伤活鱼没有出现持续伤态着色。");
        Expect(arena.PeakPollution >= 0.15f, $"受伤后污染度没有明显上涨（峰值 {arena.PeakPollution:0.00}）。");
        Expect(arena.MeatSpawned >= 1, $"没有鱼死亡化肉（存活 {arena.LivingCount}/{FishArena.FishCount}）。");
        Expect(arena.MeatConsumed >= 1 && arena.TotalHealed > 0f,
            $"肉块没有被其他鱼吞噬回血（化肉 {arena.MeatSpawned}，吞噬 {arena.MeatConsumed}）。");
        Expect(arena.CollisionsResolved > 0, "鱼群碰撞解算没有触发。");
        Expect(arena.HitEffectsSpawned > 0, "命中时没有生成受击特效。");
        Expect(arena.BubblesSpawned > 0, "鱼群游动与攻击没有带出水体气泡。");
        AssertNoHeavyStacking(arena);
        var maxPitchDeg = AssertBoundedPitch(arena);
        var (totalBursts, totalHovers, totalThreats, totalYields, totalLateral, avgFlipsPerSec) = AssertAggressionAndTurns(arena, simTicks / 60f);

        // 核对血腥污染开关可即时关闭并归零，再恢复默认开启
        arena.SetPollutionEnabled(false);
        Expect(!arena.PollutionEnabled && arena.Pollution == 0f, "关闭血腥污染开关后污染度没有清零。");
        arena.SetPollutionEnabled(true);

        GD.Print($"CombatSim: alive={arena.LivingCount}/{FishArena.FishCount} poll={arena.PeakPollution * 100f:0}% bite={arena.BitePlays} lunge={arena.LungePlays} tail={arena.TailPlays} fx={arena.HitEffectsSpawned} meat={arena.MeatSpawned} eaten={arena.MeatConsumed} burst={totalBursts} hover={totalHovers} threat={totalThreats}/{totalYields} lateral={totalLateral} bub={arena.BubblesSpawned} maxPitch={maxPitchDeg:0.0}deg flips/s={avgFlipsPerSec:0.00}");
        ExpectTailScaleVaries(arena);
        ExpectFade(arena);

        AssertShared(arena);
        Callable.From(() => Finish(arena, host)).CallDeferred();
    }

    private static void AssertDataPipeline(FishArena arena)
    {
        // 1. 验证属性表基础值、永久特征修饰、动态环境修饰隔离与 (source, stat) 唯一覆盖
        var probe = new StatSheet();
        probe.SetBase(StatId.BaseSpeed, 100f, min: 20f);
        probe.AddPermanent(StatModifier.Mul(StatId.BaseSpeed, 1.2f, "trait"));
        Expect(Mathf.IsEqualApprox(probe.GetStatic(StatId.BaseSpeed), 120f), "属性表永久乘法修饰求值异常。");
        probe.SetDynamic("injury", StatId.BaseSpeed, StatModOp.Multiply, 0.75f);
        Expect(Mathf.IsEqualApprox(probe.GetStatic(StatId.BaseSpeed), 120f), "动态修饰不应污染静态属性缓存。");
        Expect(Mathf.IsEqualApprox(probe.Get(StatId.BaseSpeed), 90f), "动态修饰求值异常。");
        probe.SetDynamic("injury", StatId.BaseSpeed, StatModOp.Add, -20f);
        Expect(Mathf.IsEqualApprox(probe.Get(StatId.BaseSpeed), 96f), "同来源切换动态操作符时未覆写旧修饰器。");
        probe.ClearDynamic("injury");
        Expect(Mathf.IsEqualApprox(probe.Get(StatId.BaseSpeed), 120f), "清除动态修饰后未恢复。");

        // 2. 验证特征数据表（重角霸体、食腐阈值）与招式目录弧度匹配（绝不在正前方空甩尾）
        foreach (var trait in Enum.GetValues<FishTrait>())
            Expect(arena.Traits.Get(trait).Id == trait, $"特征目录缺少 {trait}。");
        var ramStats = new FishGenes { Size = 1f, Mouth = 1f, Body = 1f, Tail = 1f, Speed = 1f, Trait = FishTrait.ArmoredRam }.BuildStatSheet(arena.Traits);
        Expect(ramStats.Get(StatId.LungeSuperArmor) >= 0.5f, "重角特征未通过属性表提供冲撞霸体。");
        var scavStats = new FishGenes { Size = 1f, Mouth = 1f, Body = 1f, Tail = 1f, Speed = 1f, Trait = FishTrait.Scavenger }.BuildStatSheet(arena.Traits);
        Expect(scavStats.Get(StatId.MeatSeekInjuryThreshold) <= 0f, "食腐特征未降低满血寻肉阈值。");

        Expect(arena.Attacks.Moves.Count >= 3, "招式目录缺少基础三招。");
        foreach (var move in arena.Attacks.Moves)
            Expect(GodotObject.IsInstanceValid(arena.Clips.Get(move.ClipName)), $"招式 {move.Id} 指向无效片段 {move.ClipName}。");

        var biteMove = arena.Attacks.FindByClip(OpenOceanFish.BiteClip);
        var tailMove = arena.Attacks.FindByClip(OpenOceanFish.TailSwipeClip);
        var lungeMove = arena.Attacks.FindByClip(OpenOceanFish.LungeClip);
        var rearMatch = arena.Attacks.MatchTriggerMove(ramStats, 38f, dist: 80f, facingDot: -0.6f, plannedMove: lungeMove);
        Expect(rearMatch?.ClipName == OpenOceanFish.TailSwipeClip, "侧后近距未触发尾击反制。");
        var frontWithTailPlan = arena.Attacks.MatchTriggerMove(ramStats, 38f, dist: 78f, facingDot: 0.90f, plannedMove: tailMove);
        Expect(frontWithTailPlan?.ClipName == OpenOceanFish.BiteClip, "正前方贴脸预定尾击时应兜底为撕咬而非空甩尾。");
        var midWithBitePlan = arena.Attacks.MatchTriggerMove(ramStats, 38f, dist: 140f, facingDot: 0.85f, plannedMove: biteMove);
        Expect(midWithBitePlan == null, "预定近身撕咬在中距离时不应被兜底分支抢跑为冲撞。");
        var midLunge = arena.Attacks.MatchTriggerMove(ramStats, 38f, dist: 140f, facingDot: 0.85f, plannedMove: lungeMove);
        Expect(midLunge?.ClipName == OpenOceanFish.LungeClip, "中距离正前方未按预定招式触发冲撞。");

        // 3. 验证 UtilityBrain 的最小承诺期保持与紧急高分抢占
        var aScore = 50f;
        var bScore = 0f;
        var stubA = new StubBehavior(BehaviorKind.Hunt, minCommit: 0.5f, inertia: 4f, () => aScore);
        var stubB = new StubBehavior(BehaviorKind.Flee, minCommit: 0.2f, inertia: 0f, () => bScore);
        var brain = new UtilityBrain([stubA, stubB]);
        var ctx = new FishBrainContext(arena.Fish[0], arena, arena.Rules);
        brain.Tick(ctx, 0.1d);
        Expect(brain.CurrentKind == BehaviorKind.Hunt && stubA.Enters == 1, "效用大脑未选中最高分行为。");
        bScore = 60f; // 60 < 50 + 4 + 15，承诺期内不应抖动切换
        brain.Tick(ctx, 0.1d);
        Expect(brain.CurrentKind == BehaviorKind.Hunt, "最小承诺期内相近分数不应打断当前行为。");
        bScore = 80f; // 80 >= 50 + 4 + 15，紧急行为应立即抢占
        brain.Tick(ctx, 0.1d);
        Expect(brain.CurrentKind == BehaviorKind.Flee && stubA.Exits == 1 && stubB.Enters == 1, "紧急高分行为未能抢占承诺期。");

        foreach (var fish in arena.Fish)
        {
            Expect(Mathf.IsEqualApprox(fish.MaxHp, fish.Stats.Get(StatId.MaxHp)), "鱼的最大血量未与属性表同步。");
            Expect(Mathf.IsEqualApprox(fish.Rig.Root.Scale.X, fish.Stats.Get(StatId.UniformScale)), "鱼的缩放未与属性表同步。");
        }
    }

    private sealed class StubBehavior : IFishBehavior
    {
        private readonly Func<float> _score;

        public StubBehavior(BehaviorKind kind, float minCommit, float inertia, Func<float> score)
        {
            Kind = kind;
            MinCommitSeconds = minCommit;
            InertiaBonus = inertia;
            _score = score;
        }

        public BehaviorKind Kind { get; }

        public float MinCommitSeconds { get; }

        public float InertiaBonus { get; }

        public int Enters { get; private set; }

        public int Exits { get; private set; }

        public float Evaluate(FishBrainContext ctx) => _score();

        public void OnEnter(FishBrainContext ctx) => Enters++;

        public void Tick(FishBrainContext ctx, double dt) { }

        public void OnExit(FishBrainContext ctx) => Exits++;
    }

    private static float AssertBoundedPitch(FishArena arena)
    {
        var maxRad = 0f;
        foreach (var fish in arena.Fish)
            maxRad = Mathf.Max(maxRad, fish.MaxAbsPitchObserved);
        var maxDeg = Mathf.RadToDeg(maxRad);
        Expect(maxDeg <= 46f, $"鱼出现过大俯仰角 {maxDeg:0.0}°，应当严格限制在 46° 以内。");
        return maxDeg;
    }

    private static void AssertNoHeavyStacking(FishArena arena)
    {
        for (var i = 0; i < arena.Fish.Count; i++)
        {
            var a = arena.Fish[i];
            if (!a.Alive)
                continue;
            for (var j = i + 1; j < arena.Fish.Count; j++)
            {
                var b = arena.Fish[j];
                if (!b.Alive)
                    continue;
                var minAllowed = (a.Genes.Size + b.Genes.Size) * 10f;
                var dist = a.Position.DistanceTo(b.Position);
                Expect(dist >= minAllowed,
                    $"两条活鱼严重重叠：{a.Rig.Root.Name} 与 {b.Rig.Root.Name} 距离仅 {dist:0.0}（下限 {minAllowed:0.0}）。");
            }
        }
    }

    private static bool HasPassiveReaction(FishArena arena)
    {
        foreach (var fish in arena.Fish)
        {
            if (fish.Genes.IsPassive && (fish.FleeStarts > 0 || fish.RetaliationStarts > 0))
                return true;
        }

        return false;
    }

    private static (int TotalBursts, int TotalHovers, int TotalThreats, int TotalYields, int TotalLateral, float AvgFlipsPerSec) AssertAggressionAndTurns(
        FishArena arena,
        float elapsedSeconds)
    {
        var passiveCount = 0;
        var passiveFlees = 0;
        var passiveRetaliations = 0;
        var aggressiveProactive = 0;
        var totalBursts = 0;
        var totalHovers = 0;
        var totalThreats = 0;
        var totalYields = 0;
        var totalLateral = 0;
        var totalFlips = 0;
        foreach (var fish in arena.Fish)
        {
            totalBursts += fish.BurstStarts;
            totalHovers += fish.HoverStarts;
            totalThreats += fish.ThreatDisplayStarts;
            totalYields += fish.ThreatYields;
            totalLateral += fish.LateralLineAlerts;
            totalFlips += fish.YawFlipCount;
            if (!fish.Genes.IsAggressive)
            {
                Expect(fish.ProactiveAttacksWhileClean == 0,
                    $"低污染时非高斗性鱼 {fish.Rig.Root.Name}（斗性 {fish.Genes.Aggression:0.00}）不应先手挑衅。");
            }

            if (fish.Genes.IsPassive)
            {
                passiveCount++;
                passiveFlees += fish.FleeStarts;
                passiveRetaliations += fish.RetaliationStarts;
            }
            else if (fish.Genes.IsAggressive)
            {
                aggressiveProactive += fish.ProactiveAttacks;
            }
        }

        Expect(passiveCount > 0, "场上没有生成温和型鱼。");
        Expect(passiveFlees > 0 || passiveRetaliations > 0, "温和型鱼受击后没有触发逃逸或反击。");
        Expect(aggressiveProactive > 0, "高斗性鱼没有主动发起攻击。");
        Expect(totalBursts > 0, "场上没有触发任何爆发冲刺。");
        Expect(totalHovers > 0, "场上没有鱼进入自然悬停呼吸状态。");
        var avgFlipsPerSec = elapsedSeconds > 0.1f ? totalFlips / (arena.Fish.Count * elapsedSeconds) : 0f;
        Expect(avgFlipsPerSec < 0.70f, $"单鱼平均每秒左右转身 {avgFlipsPerSec:0.00} 次，仍然过于频繁。");
        return (totalBursts, totalHovers, totalThreats, totalYields, totalLateral, avgFlipsPerSec);
    }

    public static void Finish(FishArena arena, Node host)
    {
        try
        {
            Expect(GodotObject.IsInstanceValid(arena.Fish[0].Rig.Root), "骨架在一帧后被释放了。");
            Expect(arena.Fish.Count == FishArena.FishCount, "一帧之后鱼的数量变了。");
            AssertShared(arena, swapSlot: false);
            if (!AttacksSatisfied(arena))
                throw new InvalidOperationException("一帧之后出手记录丢了。");
            GD.Print(OkLine);
            if (ShouldQuitAfterSmoke())
                host.GetTree()?.Quit();
        }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            host.GetTree()?.Quit(1);
        }
    }

    private static void ExpectTailScaleVaries(FishArena arena)
    {
        var fish = arena.Fish[1];
        var root = fish.Rig.Root.Scale;
        fish.Rig.SetSpineSineEnabled(true);
        var min = float.PositiveInfinity;
        var max = float.NegativeInfinity;
        var step = 1.0 / OpenOceanFish.SineFrequency / 8.0;
        for (var i = 0; i < 8; i++)
        {
            arena.App.TickFrame(step);
            var scale = fish.Rig.GetBone(OpenOceanFish.BoneTail).Scale.X;
            min = Mathf.Min(min, scale);
            max = Mathf.Max(max, scale);
        }

        Expect(max - min > 0.2f, $"对战里尾鳍 Scale.X 只在 {min} 到 {max} 之间。");
        Expect(Mathf.IsEqualApprox(fish.Rig.GetBone(OpenOceanFish.BoneTail).Scale.Y, 1f), "对战里尾鳍的 Y 缩放变了。");
        Expect(fish.Rig.Root.Scale.IsEqualApprox(root), "对战里的缩短改了根缩放。");
    }

    private static void ExpectFade(FishArena arena)
    {
        var fish = arena.Fish[0];
        fish.PrepareFadeForSmoke();
        Expect(fish.Rig.Root.Modulate.A > 0.99f, "倒下前的透明度不是 1。");
        Expect(!FishFlash.Source.Contains("TEXTURE", StringComparison.Ordinal), "闪白着色器又采样了 TEXTURE。");
        Expect(FishFlash.Source.Contains("COLOR.rgb = mix(COLOR.rgb, vec3(1.0), amount)", StringComparison.Ordinal),
            "闪白没有把 COLOR.rgb 混向白色。");
        arena.Step(0.5);
        Expect(fish.Rig.Root.Modulate.A < 0.85f, $"倒下后的透明度是 {fish.Rig.Root.Modulate.A}，没有变淡。");
    }

    private static void ProbeFacing(CombatFish fish)
    {
        var heading = fish.Rig.Root.Rotation;
        fish.FaceForSmoke(0f, bellyUp: false);
        Expect(FishFacing.IsBellyDown(fish.Rig), "朝右时肚皮朝上。");
        Expect(fish.Rig.Root.Scale.Y > 0f, "朝右时不该翻 Y。");
        fish.FaceForSmoke(Mathf.Acos(-0.05f), bellyUp: false);
        Expect(fish.Rig.Root.Scale.Y > 0f, "还没明显朝左就翻了。");
        fish.FaceForSmoke(Mathf.Acos(-0.5f), bellyUp: false);
        Expect(fish.Rig.Root.Scale.Y < 0f, "明显朝左时没有翻 Y。");
        Expect(FishFacing.IsBellyDown(fish.Rig), "朝左翻过去以后肚皮朝上。");
        fish.FaceForSmoke(Mathf.Pi, bellyUp: false);
        Expect(FishFacing.IsBellyDown(fish.Rig), "朝左时肚皮朝上。");
        Expect(fish.Rig.Root.Scale.Y < 0f, "朝左时没有翻 Y。");
        fish.FaceForSmoke(Mathf.Pi, bellyUp: true);
        Expect(!FishFacing.IsBellyDown(fish.Rig), "朝左倒下后肚皮仍朝下。");
        fish.FaceForSmoke(0f, bellyUp: true);
        Expect(fish.Rig.Root.Scale.Y < 0f, "朝右倒下后没有把肚皮翻上去。");
        Expect(!FishFacing.IsBellyDown(fish.Rig), "朝右倒下后肚皮仍朝下。");
        fish.FaceForSmoke(heading, bellyUp: false);
        Expect(FishFacing.IsBellyDown(fish.Rig), "朝向探针没有把鱼放回肚皮朝下。");
    }

    private static bool ShouldQuitAfterSmoke()
    {
        if (string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase))
            return true;
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            if (arg == "--smoke")
                return true;
        }

        return false;
    }

    private static void Expect(bool condition, string message)
    {
        if (condition)
            return;
        GD.PushError(message);
        throw new InvalidOperationException(message);
    }
}
