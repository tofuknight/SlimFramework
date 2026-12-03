using Godot;

namespace SlimFramework.CutoutSkeletonDemo;

/// <summary>
/// 血腥或肉块在水体中扩散的气味羽流：近处鱼先闻到、远处鱼延迟感知，形成真实生态波次。
/// </summary>
internal sealed class ScentPlume
{
    public ScentPlume(Vector2 origin, bool isBlood, float strength, float maxRadius, float lifetime)
    {
        Origin = origin;
        IsBlood = isBlood;
        Strength = strength;
        MaxRadius = maxRadius;
        Lifetime = lifetime;
        Radius = 56f;
    }

    public Vector2 Origin { get; private set; }

    public bool IsBlood { get; }

    public float Strength { get; }

    public float MaxRadius { get; }

    public float Lifetime { get; }

    public float Radius { get; private set; }

    public float Age { get; private set; }

    public bool Alive => Age < Lifetime;

    public float Intensity => Alive ? Strength * Mathf.Clamp(1f - (Age / Lifetime), 0f, 1f) : 0f;

    public void Step(float dt, Vector2 drift)
    {
        Age += dt;
        Origin += drift * (dt * 0.45f);
        Radius = Mathf.Min(MaxRadius, Radius + (150f * dt));
    }

    public float SampleAt(Vector2 point)
    {
        if (!Alive)
            return 0f;
        var dist = Origin.DistanceTo(point);
        if (dist > Radius)
            return 0f;
        var falloff = 1f - (dist / Mathf.Max(Radius, 1f));
        return Intensity * (0.35f + (0.65f * falloff));
    }
}

/// <summary>
/// 水族箱媒介与氛围层：水面光束（焦散）、柔和全局水流、漂浮微尘以及鱼群爆发/攻击带出的上浮气泡。
/// 纯轻量 2D 节点，留在本样例里，不进插件。
/// </summary>
internal sealed class AquariumAtmosphere
{
    private sealed class Bubble
    {
        public required Polygon2D Node { get; init; }
        public Vector2 Position;
        public float RiseSpeed;
        public float WobblePhase;
        public float Age;
        public float MaxAge;
    }

    private sealed class Mote
    {
        public required Polygon2D Node { get; init; }
        public Vector2 Position;
        public float SpeedScale;
        public float Phase;
    }

    private readonly Node2D _backLayer;
    private readonly Node2D _frontLayer;
    private readonly Rect2 _bounds;
    private readonly List<(Polygon2D Node, float BaseX, float Phase)> _rays = new();
    private readonly List<Mote> _motes = new();
    private readonly List<Bubble> _bubbles = new();
    private readonly Random _random;
    private float _time;

    public AquariumAtmosphere(Node parent, Rect2 bounds, Random random)
    {
        _bounds = bounds;
        _random = random;

        _backLayer = new Node2D
        {
            Name = "WaterAtmosphereBack",
            ZIndex = -8,
            ProcessMode = Node.ProcessModeEnum.Pausable
        };
        parent.AddChild(_backLayer);

        _frontLayer = new Node2D
        {
            Name = "WaterAtmosphereFront",
            ZIndex = 4,
            ProcessMode = Node.ProcessModeEnum.Pausable
        };
        parent.AddChild(_frontLayer);

        BuildLightRays();
        BuildWaterMotes();
    }

    /// <summary>轻柔的全局暗流，供悬停鱼与肉块产生极轻微的自然漂浮感。</summary>
    public Vector2 CurrentAt(Vector2 pos)
    {
        var nx = (pos.X - _bounds.Position.X) / Mathf.Max(_bounds.Size.X, 1f);
        var ny = (pos.Y - _bounds.Position.Y) / Mathf.Max(_bounds.Size.Y, 1f);
        var vx = (Mathf.Sin((_time * 0.45f) + (ny * 3.1f)) * 7.5f) + 2.5f;
        var vy = Mathf.Cos((_time * 0.38f) + (nx * 2.8f)) * 4.5f;
        return new Vector2(vx, vy);
    }

    public int BubblesSpawned { get; private set; }

    public void SpawnBubbles(Vector2 position, int count, float spread = 12f)
    {
        if (_bubbles.Count >= 48)
            return;

        for (var i = 0; i < count; i++)
        {
            if (_bubbles.Count >= 48)
                break;
            var r = 1.8f + ((float)_random.NextDouble() * 2.4f);
            var offset = new Vector2(
                ((float)(_random.NextDouble() * 2.0) - 1.0f) * spread,
                ((float)(_random.NextDouble() * 2.0) - 1.0f) * spread * 0.6f);
            var pos = position + offset;
            var node = new Polygon2D
            {
                Color = new Color(0.76f, 0.94f, 1f, 0.58f),
                Polygon = MakeOctagon(r),
                Position = pos
            };
            _frontLayer.AddChild(node);
            _bubbles.Add(new Bubble
            {
                Node = node,
                Position = pos,
                RiseSpeed = 28f + ((float)_random.NextDouble() * 34f),
                WobblePhase = (float)(_random.NextDouble() * Mathf.Tau),
                MaxAge = 1.6f + ((float)_random.NextDouble() * 1.8f)
            });
            BubblesSpawned++;
        }
    }

    public void Step(double dt)
    {
        var fdt = (float)dt;
        _time += fdt;

        // 缓慢摇曳的水面斜射光束（焦散）
        for (var i = 0; i < _rays.Count; i++)
        {
            var (node, baseX, phase) = _rays[i];
            if (!GodotObject.IsInstanceValid(node))
                continue;
            node.Position = new Vector2(baseX + (Mathf.Sin((_time * 0.42f) + phase) * 26f), _bounds.Position.Y);
            var alpha = 0.045f + (0.025f * (0.5f + (0.5f * Mathf.Sin((_time * 0.65f) + phase))));
            node.Color = new Color(0.55f, 0.88f, 0.96f, alpha);
        }

        // 随水流缓慢游移的水体微尘
        for (var i = 0; i < _motes.Count; i++)
        {
            var m = _motes[i];
            if (!GodotObject.IsInstanceValid(m.Node))
                continue;
            var drift = CurrentAt(m.Position) * (0.9f * m.SpeedScale);
            m.Position += drift * fdt;
            if (m.Position.X > _bounds.End.X - 12f) m.Position.X = _bounds.Position.X + 12f;
            if (m.Position.X < _bounds.Position.X + 12f) m.Position.X = _bounds.End.X - 12f;
            if (m.Position.Y > _bounds.End.Y - 12f) m.Position.Y = _bounds.Position.Y + 12f;
            if (m.Position.Y < _bounds.Position.Y + 12f) m.Position.Y = _bounds.End.Y - 12f;
            m.Node.Position = m.Position;
        }

        // 上浮摇摆并到水面破裂的气泡
        for (var i = _bubbles.Count - 1; i >= 0; i--)
        {
            var b = _bubbles[i];
            b.Age += fdt;
            var wobbleX = Mathf.Sin((b.Age * 5.2f) + b.WobblePhase) * 14f;
            b.Position += new Vector2(wobbleX, -b.RiseSpeed) * fdt;
            var dead = b.Age >= b.MaxAge || b.Position.Y <= _bounds.Position.Y + 8f || !GodotObject.IsInstanceValid(b.Node);
            if (dead)
            {
                if (GodotObject.IsInstanceValid(b.Node))
                    b.Node.QueueFree();
                _bubbles.RemoveAt(i);
                continue;
            }

            b.Node.Position = b.Position;
            var fade = Mathf.Clamp(1f - (b.Age / b.MaxAge), 0f, 1f);
            b.Node.Modulate = new Color(1f, 1f, 1f, fade);
        }
    }

    public void ClearBubbles()
    {
        foreach (var b in _bubbles)
        {
            if (GodotObject.IsInstanceValid(b.Node))
                b.Node.QueueFree();
        }

        _bubbles.Clear();
        BubblesSpawned = 0;
    }

    private void BuildLightRays()
    {
        const int rayCount = 5;
        for (var i = 0; i < rayCount; i++)
        {
            var baseX = _bounds.Position.X + 110f + (i * (_bounds.Size.X - 220f) / (rayCount - 1));
            var topWidth = 34f + ((i % 2) * 18f);
            var bottomWidth = topWidth * 2.4f;
            var height = _bounds.Size.Y * (0.72f + ((i % 3) * 0.08f));
            var slant = 64f;
            var poly = new Polygon2D
            {
                Color = new Color(0.55f, 0.88f, 0.96f, 0.055f),
                Position = new Vector2(baseX, _bounds.Position.Y),
                Polygon =
                [
                    new(-topWidth * 0.5f, 0f),
                    new(topWidth * 0.5f, 0f),
                    new(slant + (bottomWidth * 0.5f), height),
                    new(slant - (bottomWidth * 0.5f), height)
                ]
            };
            _backLayer.AddChild(poly);
            _rays.Add((poly, baseX, i * 1.35f));
        }

        // 顶部柔和反光水面带
        _backLayer.AddChild(new Polygon2D
        {
            Color = new Color(0.50f, 0.86f, 0.94f, 0.14f),
            Polygon =
            [
                new(_bounds.Position.X + 2f, _bounds.Position.Y + 2f),
                new(_bounds.End.X - 2f, _bounds.Position.Y + 2f),
                new(_bounds.End.X - 2f, _bounds.Position.Y + 14f),
                new(_bounds.Position.X + 2f, _bounds.Position.Y + 14f)
            ]
        });
    }

    private void BuildWaterMotes()
    {
        for (var i = 0; i < 18; i++)
        {
            var pos = new Vector2(
                _bounds.Position.X + 20f + ((float)_random.NextDouble() * (_bounds.Size.X - 40f)),
                _bounds.Position.Y + 20f + ((float)_random.NextDouble() * (_bounds.Size.Y - 40f)));
            var r = 1.2f + ((float)_random.NextDouble() * 1.4f);
            var node = new Polygon2D
            {
                Color = new Color(0.68f, 0.88f, 0.92f, 0.20f + ((float)_random.NextDouble() * 0.16f)),
                Polygon = MakeOctagon(r),
                Position = pos
            };
            _backLayer.AddChild(node);
            _motes.Add(new Mote
            {
                Node = node,
                Position = pos,
                SpeedScale = 0.55f + ((float)_random.NextDouble() * 0.85f),
                Phase = (float)(_random.NextDouble() * Mathf.Tau)
            });
        }
    }

    private static Vector2[] MakeOctagon(float r)
    {
        var pts = new Vector2[8];
        for (var i = 0; i < 8; i++)
        {
            var a = i * Mathf.Tau / 8f;
            pts[i] = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
        }

        return pts;
    }
}
