using Godot;
using SlimFramework;
using SlimFramework.CutoutSkeleton;
using SlimFramework.CutoutSkeletonDemo.Simulation;

namespace SlimFramework.CutoutSkeletonDemo;

/// <summary>
/// 八条清洁鱼的生态对战沙盘：由 <see cref="TankRules"/>、<see cref="TraitCatalog"/> 与 <see cref="AttackCatalog"/>
/// 集中配置生态参数与招式数据，通过局部血腥/肉块气味羽流驱动鱼群行为演化。
/// </summary>
internal sealed class FishArena
{
    public const int FishCount = 8;

    private readonly Node _host;
    private readonly SlimApp _app;
    private readonly OpenOceanParts _parts = new();
    private readonly List<CombatFish> _fish = new(FishCount);
    private readonly List<MeatChunk> _meats = new();
    private readonly List<HitEffect> _effects = new();
    private readonly List<ScentPlume> _scents = new();
    private readonly Random _random;
    private Polygon2D? _tankFill;
    private AquariumAtmosphere? _atmosphere;
    private Node2D? _overlayRoot;
    private OpenOceanClipSet? _clips;
    private Label? _status;
    private Label? _leaderLabel;
    private Button? _pauseButton;
    private Button? _bloodButton;
    private bool _fastForward;
    private bool _reported;

    public FishArena(Node host, SlimApp app, TankRules? rules = null, TraitCatalog? traits = null, AttackCatalog? attacks = null)
    {
        _host = host;
        _app = app;
        Rules = rules ?? TankRules.CreateDefault();
        Traits = traits ?? TraitCatalog.Default;
        Attacks = attacks ?? AttackCatalog.Default;
        _random = new Random(CutoutCombatSmoke.ShouldFastForward() ? 20261122 : System.Environment.TickCount);
    }

    public TankRules Rules { get; }

    public TraitCatalog Traits { get; }

    public AttackCatalog Attacks { get; }

    public Rect2 Bounds { get; } = new(56f, 48f, 1168f, 624f);

    public SlimApp App => _app;

    public OpenOceanParts Parts => _parts;

    public Random Random => _random;

    public IReadOnlyList<CombatFish> Fish => _fish;

    public IReadOnlyList<MeatChunk> Meats => _meats;

    public OpenOceanClipSet Clips => _clips ?? throw new InvalidOperationException("片段还没建好。");

    public int BitePlays { get; private set; }

    public int LungePlays { get; private set; }

    public int TailPlays { get; private set; }

    public int VerifiedBite { get; private set; }

    public int VerifiedLunge { get; private set; }

    public int VerifiedTail { get; private set; }

    public int MeatSpawned { get; private set; }

    public int MeatConsumed { get; private set; }

    public float TotalHealed { get; private set; }

    public int CollisionsResolved { get; private set; }

    public int HitEffectsSpawned { get; private set; }

    public int BubblesSpawned => _atmosphere?.BubblesSpawned ?? 0;

    /// <summary>是否开启血腥/污染度狂躁机制（可在 UI 或按 B 随时开关，底层直连 TankRules）。</summary>
    public bool PollutionEnabled => Rules.PollutionEnabled;

    /// <summary>鱼缸污染/血腥度 [0..1]。受伤与尸体推高污染，促使鱼群斗性上涨并围攻伤鱼。</summary>
    public float Pollution { get; private set; }

    public float PeakPollution { get; private set; }

    public bool SawBellyUpAlive { get; private set; }

    public bool SawWave { get; private set; }

    public bool SawBrightFlash { get; private set; }

    public bool SawInjuryTint { get; private set; }

    public int FlashStarts
    {
        get
        {
            var count = 0;
            foreach (var fish in _fish)
                count += fish.FlashStarts;
            return count;
        }
    }

    public int LivingCount
    {
        get
        {
            var count = 0;
            foreach (var fish in _fish)
            {
                if (fish.Alive)
                    count++;
            }

            return count;
        }
    }

    public void Start()
    {
        try
        {
            BuildTank();
            BuildUi();
            Spawn();
            if (CutoutCombatSmoke.ShouldFastForward())
            {
                _fastForward = true;
                CutoutCombatSmoke.Run(this, _host);
            }
            else
            {
                CutoutCombatSmoke.AssertSpawned(this);
                CutoutCombatSmoke.AssertShared(this);
            }

            RefreshStatus();
        }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            _host.GetTree()?.Quit(1);
        }
    }

    public void OnProcess(double delta)
    {
        if (_fastForward || _host.GetTree().Paused)
            return;
        Step(Math.Min(delta, 0.05d));
        RefreshStatus();
        if (_reported || !CutoutCombatSmoke.AttacksSatisfied(this))
            return;
        _reported = true;
        CutoutCombatSmoke.Finish(this, _host);
    }

    public void OnInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
            return;

        switch (key.Keycode)
        {
            case Key.P:
                TogglePause();
                break;
            case Key.R:
                Restart();
                break;
            case Key.M:
                GoToSlotSwap();
                break;
            case Key.B:
                TogglePollution();
                break;
            default:
                return;
        }

        _host.GetViewport()?.SetInputAsHandled();
    }

    public void Step(double dt)
    {
        _atmosphere?.Step(dt);

        var fdt = (float)dt;
        for (var i = _scents.Count - 1; i >= 0; i--)
        {
            var plume = _scents[i];
            plume.Step(fdt, WaterCurrentAt(plume.Origin));
            if (!plume.Alive)
                _scents.RemoveAt(i);
        }

        for (var i = _meats.Count - 1; i >= 0; i--)
        {
            var meat = _meats[i];
            meat.Step(dt, this);
            if (!meat.Available)
            {
                meat.Dispose();
                _meats.RemoveAt(i);
            }
        }

        for (var i = _effects.Count - 1; i >= 0; i--)
        {
            var fx = _effects[i];
            fx.Step(dt);
            if (!fx.Alive)
            {
                fx.Dispose();
                _effects.RemoveAt(i);
            }
        }

        for (var i = 0; i < _fish.Count; i++)
            _fish[i].Step(dt, this);
        ResolveCollisions();
        StepPollution(dt);
        NoteAttacks();
        NotePresentation();
    }

    public void SpawnHitEffect(Vector2 position, Vector2 impactDir, ImpactVfxKind kind, bool isKill = false)
    {
        var fx = HitEffect.CreateImpact(_host, Clamp(position), impactDir, kind, bloody: PollutionEnabled, isKill: isKill);
        _effects.Add(fx);
        HitEffectsSpawned++;
    }

    public void SpawnDashStreak(Vector2 position, Vector2 forwardDir)
    {
        var fx = HitEffect.CreateDashStreak(_host, Clamp(position), forwardDir);
        _effects.Add(fx);
        _atmosphere?.SpawnBubbles(position, count: 1, spread: 8f);
    }

    public void SpawnBubbles(Vector2 position, int count = 2, float spread = 12f) =>
        _atmosphere?.SpawnBubbles(position, count, spread);

    public Vector2 WaterCurrentAt(Vector2 pos) =>
        _atmosphere?.CurrentAt(pos) ?? Vector2.Zero;

    public void EmitBloodScent(Vector2 origin, float strength)
    {
        if (!PollutionEnabled || strength <= 0f)
            return;
        _scents.Add(new ScentPlume(origin, isBlood: true, strength: strength, maxRadius: Rules.BloodScentMaxRadius, lifetime: Rules.BloodScentLifetime));
    }

    public void EmitMeatScent(Vector2 origin) =>
        _scents.Add(new ScentPlume(origin, isBlood: false, strength: 1f, maxRadius: Rules.MeatScentMaxRadius, lifetime: Rules.MeatScentLifetime));

    /// <summary>
    /// 局部血腥气味浓度 [0..1]：近处鱼先闻到流血并率先躁动，远处鱼随气味羽流扩散滞后感知。
    /// </summary>
    public float SampleBloodArousalAt(Vector2 pos)
    {
        if (!PollutionEnabled)
            return 0f;
        var local = 0f;
        for (var i = 0; i < _scents.Count; i++)
        {
            if (_scents[i].IsBlood)
                local += _scents[i].SampleAt(pos);
        }

        // 局部扩散羽流主导，叠加微弱全缸背景污染，保证近处先躁动、远处滞后跟进
        return Mathf.Clamp((local * Rules.LocalScentWeight) + (Pollution * Rules.GlobalPollutionBackgroundWeight), 0f, 1f);
    }

    public bool HasMeatScentAt(Vector2 pos)
    {
        for (var i = 0; i < _scents.Count; i++)
        {
            if (!_scents[i].IsBlood && _scents[i].SampleAt(pos) > 0.05f)
                return true;
        }

        return false;
    }

    public void SetPollutionEnabled(bool enabled)
    {
        Rules.PollutionEnabled = enabled;
        if (!enabled)
        {
            Pollution = 0f;
            _scents.RemoveAll(s => s.IsBlood);
            UpdateWaterColor();
        }

        RefreshStatus();
    }

    public void AddBloodPollution(float amount)
    {
        if (!PollutionEnabled || amount <= 0f)
            return;
        Pollution = Mathf.Clamp(Pollution + amount, 0f, 1f);
        PeakPollution = Mathf.Max(PeakPollution, Pollution);
    }

    private void StepPollution(double dt)
    {
        if (!PollutionEnabled)
        {
            Pollution = 0f;
            UpdateWaterColor();
            return;
        }

        var fdt = (float)dt;
        // 受伤活鱼持续渗血、未吃掉的肉块缓慢污染水体；无人流血时水体缓慢自净
        var gain = _meats.Count * Rules.MeatPollutionPerSecond;
        foreach (var fish in _fish)
        {
            if (fish.Alive && fish.InjuryRatio > 0.05f)
                gain += fish.InjuryRatio * Rules.WoundedPollutionPerSecond;
        }

        Pollution = Mathf.Clamp(Pollution + ((gain - Rules.NaturalFilterPerSecond) * fdt), 0f, 1f);
        PeakPollution = Mathf.Max(PeakPollution, Pollution);
        UpdateWaterColor();
    }

    private void UpdateWaterColor()
    {
        if (_tankFill == null || !GodotObject.IsInstanceValid(_tankFill))
            return;
        var cleanWater = new Color(0.012f, 0.055f, 0.09f);
        var bloodyWater = new Color(0.14f, 0.042f, 0.058f);
        _tankFill.Color = cleanWater.Lerp(bloodyWater, PollutionEnabled ? Pollution * 0.85f : 0f);
    }

    /// <summary>
    /// 按质量加权的前后双圆碰撞解算：鱼群在追逐、冲撞、抢肉时不会互相穿模叠在一起，
    /// 大鱼更沉稳，小鱼更容易被顶开并顺势滑开。
    /// </summary>
    private void ResolveCollisions()
    {
        for (var iter = 0; iter < Rules.CollisionIterations; iter++)
        {
            for (var i = 0; i < _fish.Count; i++)
            {
                var a = _fish[i];
                if (!a.Alive)
                    continue;
                var capA = a.GetCollisionCapsules();
                for (var j = i + 1; j < _fish.Count; j++)
                {
                    var b = _fish[j];
                    if (!b.Alive)
                        continue;
                    var capB = b.GetCollisionCapsules();
                    if (!FindDeepestOverlap(capA, capB, out var normal, out var overlap))
                        continue;

                    var invMassA = 1f / a.Stats.Get(StatId.Mass);
                    var invMassB = 1f / b.Stats.Get(StatId.Mass);
                    var invSum = invMassA + invMassB;
                    var push = overlap * Rules.CollisionPushFactor;
                    a.ApplyCollisionPush(-normal * (push * (invMassA / invSum)), this);
                    b.ApplyCollisionPush(normal * (push * (invMassB / invSum)), this);
                    CollisionsResolved++;
                    capA = a.GetCollisionCapsules();
                }
            }
        }

        for (var i = 0; i < _fish.Count; i++)
        {
            if (_fish[i].Alive)
                _fish[i].SyncOverlayNow();
        }
    }

    private static bool FindDeepestOverlap(
        (Vector2 FrontCenter, float FrontRadius, Vector2 RearCenter, float RearRadius) a,
        (Vector2 FrontCenter, float FrontRadius, Vector2 RearCenter, float RearRadius) b,
        out Vector2 bestNormal,
        out float maxOverlap)
    {
        bestNormal = Vector2.Right;
        maxOverlap = 0f;
        CheckPair(a.FrontCenter, a.FrontRadius, b.FrontCenter, b.FrontRadius, ref bestNormal, ref maxOverlap);
        CheckPair(a.FrontCenter, a.FrontRadius, b.RearCenter, b.RearRadius, ref bestNormal, ref maxOverlap);
        CheckPair(a.RearCenter, a.RearRadius, b.FrontCenter, b.FrontRadius, ref bestNormal, ref maxOverlap);
        CheckPair(a.RearCenter, a.RearRadius, b.RearCenter, b.RearRadius, ref bestNormal, ref maxOverlap);
        return maxOverlap > 0.2f;
    }

    private static void CheckPair(
        Vector2 ca,
        float ra,
        Vector2 cb,
        float rb,
        ref Vector2 bestNormal,
        ref float maxOverlap)
    {
        var delta = cb - ca;
        var minDist = ra + rb;
        var distSq = delta.LengthSquared();
        if (distSq >= minDist * minDist)
            return;
        var dist = Mathf.Sqrt(distSq);
        var overlap = minDist - dist;
        if (overlap <= maxOverlap)
            return;
        maxOverlap = overlap;
        bestNormal = dist > 0.001f ? delta / dist : Vector2.Right;
    }

    public void NotifyAttack(string clip)
    {
        switch (Attacks.FindByClip(clip)?.ImpactVfx)
        {
            case ImpactVfxKind.Bite:
                BitePlays++;
                break;
            case ImpactVfxKind.Lunge:
                LungePlays++;
                break;
            case ImpactVfxKind.TailSwipe:
                TailPlays++;
                break;
        }
    }

    public void SpawnMeat(Vector2 origin, FishGenes deadGenes, StatSheet deadStats)
    {
        var size = deadStats.Get(StatId.UniformScale) / CleanerFish.CombatScale;
        var count = size >= 1.15f ? 3 : size >= 0.92f ? 2 : 1;
        var healPerChunk = Mathf.Round((deadStats.Get(StatId.MaxHp) * Rules.MeatHealTotalRatio) / count);
        var radius = Mathf.Lerp(6f, 9f, (size - 0.75f) / 0.60f);
        for (var i = 0; i < count; i++)
        {
            var angle = (float)(_random.NextDouble() * Mathf.Tau);
            var speed = 46f + ((float)_random.NextDouble() * 58f);
            var offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (8f + (i * 5f));
            var impulse = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed;
            var bobPhase = (float)(_random.NextDouble() * Mathf.Tau);
            var chunk = new MeatChunk(_host, Clamp(origin + offset), impulse, healPerChunk, radius, bobPhase);
            _meats.Add(chunk);
            MeatSpawned++;
        }

        AddBloodPollution(Rules.DeathPollutionGain);
        EmitBloodScent(origin, 0.85f);
        EmitMeatScent(origin);
        SpawnBubbles(origin, count: 5, spread: 18f);
    }

    public void NotifyMeatConsumed(float healed)
    {
        MeatConsumed++;
        TotalHealed += healed;
        Pollution = Mathf.Max(0f, Pollution - Rules.MeatEatPollutionRelief);
    }

    public MeatChunk? FindNearestMeat(Vector2 from, float maxRange)
    {
        MeatChunk? best = null;
        var bestSq = maxRange * maxRange;
        foreach (var meat in _meats)
        {
            if (!meat.Available)
                continue;
            var distSq = from.DistanceSquaredTo(meat.Position);
            if (distSq < bestSq)
            {
                bestSq = distSq;
                best = meat;
            }
        }

        return best;
    }

    public Vector2 RandomPoint()
    {
        var min = Bounds.Position + new Vector2(70f, 56f);
        var size = Bounds.Size - new Vector2(140f, 112f);
        return new Vector2(
            min.X + ((float)_random.NextDouble() * size.X),
            min.Y + ((float)_random.NextDouble() * size.Y));
    }

    public int NextInt(int exclusiveMax) => _random.Next(exclusiveMax);

    public double NextDouble() => _random.NextDouble();

    public Vector2 Clamp(Vector2 point)
    {
        var min = Bounds.Position + new Vector2(36f, 28f);
        var max = Bounds.End - new Vector2(36f, 28f);
        return new Vector2(Mathf.Clamp(point.X, min.X, max.X), Mathf.Clamp(point.Y, min.Y, max.Y));
    }

    public Vector2 Separation(CombatFish self)
    {
        var push = Vector2.Zero;
        var selfRadius = self.Stats.Get(StatId.Radius);
        foreach (var other in _fish)
        {
            if (!other.Alive || ReferenceEquals(other, self))
                continue;
            // 软分离半径略大于前后双圆碰撞包络，让鱼在撞上之前就柔顺错开
            var range = (selfRadius + other.Stats.Get(StatId.Radius)) * Rules.SoftSeparationScale;
            var delta = self.Position - other.Position;
            var distSq = delta.LengthSquared();
            if (distSq < 1f || distSq > range * range)
                continue;
            var dist = Mathf.Sqrt(distSq);
            push += (delta / dist) * (range - dist);
        }

        return push * Rules.SoftSeparationStrength;
    }

    public Vector2 WallPush(Vector2 point)
    {
        var push = Vector2.Zero;
        var edge = Rules.WallEdgeMargin;
        var min = Bounds.Position;
        var max = Bounds.End;
        if (point.X < min.X + edge)
            push.X += (min.X + edge - point.X) / edge;
        else if (point.X > max.X - edge)
            push.X -= (point.X - (max.X - edge)) / edge;
        if (point.Y < min.Y + edge)
            push.Y += (min.Y + edge - point.Y) / edge;
        else if (point.Y > max.Y - edge)
            push.Y -= (point.Y - (max.Y - edge)) / edge;
        return push * Rules.WallPushStrength;
    }

    private void BuildTank()
    {
        var tank = new Node2D
        {
            Name = "Tank",
            ZIndex = -10
        };
        _host.AddChild(tank);
        var points = RectPoints(Bounds);
        _tankFill = new Polygon2D
        {
            Color = new Color(0.012f, 0.055f, 0.09f),
            Polygon = points
        };
        tank.AddChild(_tankFill);
        tank.AddChild(new Line2D
        {
            Width = 4f,
            DefaultColor = new Color(0.45f, 0.78f, 0.84f),
            Closed = true,
            Points = points
        });

        _overlayRoot = new Node2D
        {
            Name = "StatusOverlay",
            ZIndex = 5,
            ProcessMode = Node.ProcessModeEnum.Pausable
        };
        _host.AddChild(_overlayRoot);

        _atmosphere = new AquariumAtmosphere(_host, Bounds, _random);
    }

    private void BuildUi()
    {
        var layer = new CanvasLayer { Layer = 10 };
        _host.AddChild(layer);
        var box = new VBoxContainer { Position = new Vector2(20, 14) };
        box.AddThemeConstantOverride("separation", 5);
        layer.AddChild(box);
        var title = new Label { Text = "鱼缸生态对战验证" };
        title.AddThemeFontSizeOverride("font_size", 22);
        box.AddChild(title);
        box.AddChild(new Label { Text = "指示灯：红=猎杀  紫=威慑  黄=脱离  橙=反击  青=逃逸  绿=抢肉  淡蓝=悬停    |    B 血腥    P 暂停    R 重开    M 换装" });

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        box.AddChild(row);
        _pauseButton = MakeButton("暂停");
        _pauseButton.Pressed += TogglePause;
        row.AddChild(_pauseButton);
        var restart = MakeButton("重开");
        restart.Pressed += Restart;
        row.AddChild(restart);
        _bloodButton = MakeButton("血腥：开");
        _bloodButton.CustomMinimumSize = new Vector2(104, 34);
        _bloodButton.Pressed += TogglePollution;
        row.AddChild(_bloodButton);
        var back = MakeButton("换装");
        back.Pressed += GoToSlotSwap;
        row.AddChild(back);

        _status = new Label();
        _status.AddThemeFontSizeOverride("font_size", 16);
        box.AddChild(_status);

        _leaderLabel = new Label();
        _leaderLabel.AddThemeFontSizeOverride("font_size", 14);
        box.AddChild(_leaderLabel);
    }

    private static Button MakeButton(string text) => new()
    {
        Text = text,
        FocusMode = Control.FocusModeEnum.None,
        CustomMinimumSize = new Vector2(88, 34)
    };

    private void Spawn()
    {
        ClearFish();
        for (var i = 0; i < Rules.FishCount; i++)
            _fish.Add(CreateFish(i));

        _clips = OpenOceanFish.CreateClipSet(_fish[0].Rig);
        foreach (var fish in _fish)
        {
            OpenOceanFish.BindClipSet(fish.Rig, _clips);
            fish.Boot(this);
        }
    }

    private CombatFish CreateFish(int index)
    {
        var genes = FishGenes.CreateRandom(_random, index, Traits);
        var stats = genes.BuildStatSheet(Traits);
        var body = TierFromGene(genes.Body);
        var frequency = 1.05f + ((float)_random.NextDouble() * 0.5f);
        var module = _app.Get<CutoutSkeletonModule>();
        var definition = CleanerFish.Definition(CleanerFish.Game, frequency);
        var rig = module.Attach(_host, definition, $"Fish{index:00}");
        rig.Root.ProcessMode = Node.ProcessModeEnum.Pausable;
        // 轻纵深层次：背景/中景/前景交错，营造水体空间感（保持 Alpha=1 与缩放不变）
        var depthLayer = (index % 3) - 1; // -1, 0, +1
        rig.Root.ZIndex = 1 + depthLayer;
        var spawn = SpawnPoint(index);
        rig.Root.Position = new Vector2(Mathf.Round(spawn.X), Mathf.Round(spawn.Y));
        // 初始朝向偏水平（朝左或朝右 ±20°），避免开场直上直下
        var baseHorizontal = _random.Next(2) == 0 ? 0f : Mathf.Pi;
        var pitchOffset = ((float)(_random.NextDouble() * 2.0) - 1.0f) * 0.35f;
        rig.Root.Rotation = Mathf.Wrap(baseHorizontal + pitchOffset, -Mathf.Pi, Mathf.Pi);
        CleanerFish.ApplyGeneMorphology(rig, stats);
        var depthTint = depthLayer < 0
            ? new Color(0.86f, 0.92f, 0.97f, 1f)
            : depthLayer > 0
                ? Colors.White
                : new Color(0.95f, 0.98f, 1f, 1f);
        rig.Root.Modulate = depthTint;
        foreach (var slot in rig.SlotIds)
            rig.GetSlotNode(slot).TextureFilter = CanvasItem.TextureFilterEnum.Nearest;

        return new CombatFish(rig, body, genes, stats, CleanerFish.SpeciesName, _overlayRoot ?? _host, Attacks, depthTint);
    }

    private static int TierFromGene(float gene) =>
        gene < 0.95f ? 0 : gene < 1.22f ? 1 : 2;

    private Vector2 SpawnPoint(int index)
    {
        const int columns = 4;
        var column = index % columns;
        var row = index / columns;
        var x = Bounds.Position.X + 190f + (column * 260f);
        var y = Bounds.Position.Y + 185f + (row * 250f);
        x += (float)((_random.NextDouble() * 52.0) - 26.0);
        y += (float)((_random.NextDouble() * 44.0) - 22.0);
        return Clamp(new Vector2(x, y));
    }

    private void ClearFish()
    {
        var module = _app.Get<CutoutSkeletonModule>();
        foreach (var fish in _fish)
        {
            fish.DisposeOverlay();
            module.Detach(fish.Rig);
            if (GodotObject.IsInstanceValid(fish.Rig.Root))
                fish.Rig.Root.QueueFree();
        }

        foreach (var meat in _meats)
            meat.Dispose();
        _meats.Clear();

        foreach (var fx in _effects)
            fx.Dispose();
        _effects.Clear();
        _scents.Clear();
        _atmosphere?.ClearBubbles();

        _fish.Clear();
        BitePlays = 0;
        LungePlays = 0;
        TailPlays = 0;
        VerifiedBite = 0;
        VerifiedLunge = 0;
        VerifiedTail = 0;
        MeatSpawned = 0;
        MeatConsumed = 0;
        TotalHealed = 0f;
        CollisionsResolved = 0;
        HitEffectsSpawned = 0;
        Pollution = 0f;
        PeakPollution = 0f;
        UpdateWaterColor();
        SawBellyUpAlive = false;
        SawWave = false;
        SawBrightFlash = false;
        SawInjuryTint = false;
    }

    private void NoteAttacks()
    {
        if (_clips == null)
            return;
        foreach (var fish in _fish)
        {
            if (!fish.DealsDamage || fish.ActiveClip == null)
                continue;
            var clip = fish.ActiveClip;
            if (fish.Rig.CurrentClip != clip || fish.Rig.GetClip(clip) != _clips.Get(clip))
                continue;
            switch (Attacks.FindByClip(clip)?.ImpactVfx)
            {
                case ImpactVfxKind.Bite:
                    VerifiedBite++;
                    break;
                case ImpactVfxKind.Lunge:
                    VerifiedLunge++;
                    break;
                case ImpactVfxKind.TailSwipe:
                    VerifiedTail++;
                    break;
            }
        }
    }

    private void NotePresentation()
    {
        foreach (var fish in _fish)
        {
            if (fish.Alive && !FishFacing.IsBellyDown(fish.Rig))
                SawBellyUpAlive = true;
            if (fish.FlashAmount > 0.45f)
                SawBrightFlash = true;
            if (fish.Alive && fish.InjuryAmount > 0.15f)
                SawInjuryTint = true;
            var front = fish.Rig.GetBone(OpenOceanFish.BoneSpineFront).Rotation;
            var tail = fish.Rig.GetBone(OpenOceanFish.BoneTail).Rotation;
            if (Mathf.Abs(front - tail) > 0.08f)
                SawWave = true;
        }
    }

    private void TogglePause()
    {
        var tree = _host.GetTree();
        tree.Paused = !tree.Paused;
        RefreshStatus();
    }

    private void TogglePollution() => SetPollutionEnabled(!PollutionEnabled);

    private void Restart()
    {
        var tree = _host.GetTree();
        if (tree.Paused)
            tree.Paused = false;
        Spawn();
        RefreshStatus();
    }

    private void GoToSlotSwap()
    {
        var tree = _host.GetTree();
        tree.Paused = false;
        tree.ChangeSceneToFile(CutoutScenes.SlotSwap);
    }

    private void RefreshStatus()
    {
        if (_status == null)
            return;
        var paused = _host.GetTree().Paused;
        var tail = paused
            ? "    暂停"
            : LivingCount switch
            {
                0 => "    同归于尽",
                1 => "    决出胜者",
                _ => ""
            };
        var pollText = PollutionEnabled ? $"污染度 {Pollution * 100f:0}%" : "血腥：关";
        _status.Text = $"剩余 {LivingCount}/{Rules.FishCount}    {pollText}    咬合 {BitePlays}    冲撞 {LungePlays}    尾击 {TailPlays}    化肉 {MeatSpawned}    吞噬 {MeatConsumed}{tail}";
        if (_pauseButton != null)
            _pauseButton.Text = paused ? "继续" : "暂停";
        if (_bloodButton != null)
            _bloodButton.Text = PollutionEnabled ? "血腥：开" : "血腥：关";

        if (_leaderLabel != null)
        {
            CombatFish? leader = null;
            foreach (var fish in _fish)
            {
                if (!fish.Alive)
                    continue;
                if (leader == null || fish.Kills > leader.Kills || (fish.Kills == leader.Kills && fish.Hp > leader.Hp))
                    leader = fish;
            }

            _leaderLabel.Text = leader == null
                ? ""
                : $"领跑个体：{leader.Rig.Root.Name} ({leader.Species} · {leader.Genes.TemperLabel} · {leader.Genes.TraitLabel})  HP {leader.Hp:0}/{leader.MaxHp:0}  击杀 {leader.Kills}  进食 {leader.MealsEaten}  斗性 {leader.Genes.Aggression:0.00}  体型 {leader.Genes.Size:0.00}";
        }
    }

    private static Vector2[] RectPoints(Rect2 rect)
    {
        var min = rect.Position;
        var max = rect.End;
        return [new(min.X, min.Y), new(max.X, min.Y), new(max.X, max.Y), new(min.X, max.Y)];
    }
}
