using Godot;
using SlimFramework.CutoutSkeletonDemo.Simulation;

namespace SlimFramework.CutoutSkeletonDemo;

/// <summary>
/// 轻量 2D 像素风战斗视觉反馈：
/// - Bite：上下像素咬合牙印弧 + 血滴/水花；
/// - Lunge：大冲击环 + 方向尖刺火星 + 冲刺水流尾迹；
/// - TailSwipe：金色扇形甩尾水波弧；
/// - Kill：终结双环爆裂 + 血雾/气泡。
/// </summary>
internal sealed class HitEffect
{
    private readonly Node2D _root;
    private readonly Polygon2D? _flashCore;
    private readonly Polygon2D? _ring;
    private readonly Polygon2D? _ring2;
    private readonly Polygon2D? _chompTop;
    private readonly Polygon2D? _chompBottom;
    private readonly Polygon2D? _crescent;
    private readonly List<(Polygon2D Node, Vector2 Velocity, float BaseScale)> _sparks = new();
    private readonly float _duration;
    private readonly float _ringMaxScale;
    private readonly bool _isChomp;
    private readonly bool _isCrescent;
    private float _age;

    private HitEffect(
        Node parent,
        Vector2 position,
        float rotation,
        float duration,
        float ringMaxScale,
        bool isChomp,
        bool isCrescent,
        Polygon2D? flashCore,
        Polygon2D? ring,
        Polygon2D? ring2,
        Polygon2D? chompTop,
        Polygon2D? chompBottom,
        Polygon2D? crescent)
    {
        _duration = duration;
        _ringMaxScale = ringMaxScale;
        _isChomp = isChomp;
        _isCrescent = isCrescent;
        _flashCore = flashCore;
        _ring = ring;
        _ring2 = ring2;
        _chompTop = chompTop;
        _chompBottom = chompBottom;
        _crescent = crescent;

        _root = new Node2D
        {
            Name = "HitEffect",
            Position = position,
            Rotation = rotation,
            ZIndex = 7,
            ProcessMode = Node.ProcessModeEnum.Pausable
        };

        if (_ring2 != null) _root.AddChild(_ring2);
        if (_ring != null) _root.AddChild(_ring);
        if (_crescent != null) _root.AddChild(_crescent);
        if (_chompTop != null) _root.AddChild(_chompTop);
        if (_chompBottom != null) _root.AddChild(_chompBottom);
        if (_flashCore != null) _root.AddChild(_flashCore);

        parent.AddChild(_root);
    }

    public static HitEffect CreateImpact(Node parent, Vector2 position, Vector2 impactDir, ImpactVfxKind kind, bool bloody, bool isKill)
    {
        var angle = impactDir.LengthSquared() > 0.001f ? impactDir.Angle() : 0f;

        if (isKill)
        {
            var ring = new Polygon2D
            {
                Color = bloody ? new Color(0.98f, 0.25f, 0.24f, 0.92f) : new Color(0.95f, 0.98f, 1f, 0.92f),
                Polygon = MakeRing(14f, 9f)
            };
            var ring2 = new Polygon2D
            {
                Color = new Color(1f, 0.95f, 0.78f, 0.85f),
                Polygon = MakeRing(10f, 6f)
            };
            var core = new Polygon2D
            {
                Color = new Color(1f, 0.98f, 0.90f, 0.98f),
                Polygon = MakeDiamond(15f)
            };
            var fx = new HitEffect(parent, position, 0f, duration: 0.42f, ringMaxScale: 3.2f,
                isChomp: false, isCrescent: false, core, ring, ring2, null, null, null);
            var dropColor = bloody ? new Color(0.92f, 0.16f, 0.20f, 0.95f) : new Color(0.75f, 0.94f, 1f, 0.95f);
            fx.AddRadialSparks(12, angle, 90f, 190f, 3.8f, dropColor, new Color(1f, 0.94f, 0.72f, 0.95f), fullCircle: true);
            return fx;
        }

        if (kind == ImpactVfxKind.Bite)
        {
            var fangColor = new Color(1f, 0.98f, 0.90f, 0.96f);
            var topJaw = new Polygon2D { Color = fangColor, Polygon = MakeFangRow(top: true), Position = new Vector2(0f, -11f) };
            var botJaw = new Polygon2D { Color = fangColor, Polygon = MakeFangRow(top: false), Position = new Vector2(0f, 11f) };
            var ring = new Polygon2D
            {
                Color = bloody ? new Color(0.95f, 0.22f, 0.22f, 0.85f) : new Color(0.86f, 0.96f, 1f, 0.85f),
                Polygon = MakeRing(10f, 7f)
            };
            var core = new Polygon2D
            {
                Color = new Color(1f, 0.92f, 0.84f, 0.92f),
                Polygon = MakeDiamond(8f)
            };
            var fx = new HitEffect(parent, position, angle, duration: 0.26f, ringMaxScale: 1.85f,
                isChomp: true, isCrescent: false, core, ring, null, topJaw, botJaw, null);
            var dropColor = bloody ? new Color(0.94f, 0.16f, 0.20f, 0.95f) : new Color(0.82f, 0.96f, 1f, 0.95f);
            fx.AddRadialSparks(6, 0f, 70f, 130f, 3.0f, dropColor, fangColor, fullCircle: false);
            return fx;
        }

        if (kind == ImpactVfxKind.TailSwipe)
        {
            var crescent = new Polygon2D
            {
                Color = new Color(1f, 0.84f, 0.30f, 0.92f),
                Polygon = MakeCrescent(22f, 13f)
            };
            var ring = new Polygon2D
            {
                Color = new Color(0.98f, 0.90f, 0.52f, 0.78f),
                Polygon = MakeRing(11f, 8f)
            };
            var core = new Polygon2D
            {
                Color = new Color(1f, 0.96f, 0.72f, 0.95f),
                Polygon = MakeDiamond(9f)
            };
            var fx = new HitEffect(parent, position, angle, duration: 0.30f, ringMaxScale: 2.15f,
                isChomp: false, isCrescent: true, core, ring, null, null, null, crescent);
            fx.AddRadialSparks(7, 0f, 80f, 150f, 3.2f, new Color(1f, 0.80f, 0.28f, 0.95f), new Color(0.85f, 0.97f, 1f, 0.95f), fullCircle: false);
            return fx;
        }

        // Lunge（冲撞）：明显白色大冲击波 + 方向尖刺火花
        {
            var ring = new Polygon2D
            {
                Color = new Color(0.88f, 0.97f, 1f, 0.94f),
                Polygon = MakeRing(13f, 8.5f)
            };
            var ring2 = new Polygon2D
            {
                Color = bloody ? new Color(0.96f, 0.30f, 0.26f, 0.80f) : new Color(1f, 0.88f, 0.45f, 0.85f),
                Polygon = MakeRing(9f, 5.5f)
            };
            var core = new Polygon2D
            {
                Color = new Color(1f, 0.99f, 0.88f, 0.98f),
                Polygon = MakeDiamond(13f)
            };
            var fx = new HitEffect(parent, position, angle, duration: 0.34f, ringMaxScale: 2.75f,
                isChomp: false, isCrescent: false, core, ring, ring2, null, null, null);
            var sparkCol = bloody ? new Color(0.95f, 0.28f, 0.24f, 0.95f) : new Color(1f, 0.88f, 0.38f, 0.95f);
            fx.AddRadialSparks(9, 0f, 110f, 195f, 3.5f, sparkCol, new Color(0.92f, 0.98f, 1f, 0.95f), fullCircle: false);
            return fx;
        }
    }

    /// <summary>冲刺尾流速度线与气泡，让 Lunge 突进轨迹一眼可见。</summary>
    public static HitEffect CreateDashStreak(Node parent, Vector2 position, Vector2 forwardDir)
    {
        var angle = forwardDir.LengthSquared() > 0.001f ? forwardDir.Angle() : 0f;
        var streak = new Polygon2D
        {
            Color = new Color(0.82f, 0.95f, 1f, 0.72f),
            Polygon =
            [
                new(-18f, -1.6f),
                new(6f, -0.7f),
                new(6f, 0.7f),
                new(-18f, 1.6f)
            ]
        };
        var fx = new HitEffect(parent, position, angle, duration: 0.20f, ringMaxScale: 1f,
            isChomp: false, isCrescent: false, streak, null, null, null, null, null);
        fx.AddRadialSparks(2, Mathf.Pi, 22f, 48f, 2.2f, new Color(0.75f, 0.94f, 1f, 0.75f), new Color(1f, 1f, 1f, 0.70f), fullCircle: false);
        return fx;
    }

    public bool Alive => _age < _duration && GodotObject.IsInstanceValid(_root);

    public void Step(double dt)
    {
        if (!Alive)
            return;
        var fdt = (float)dt;
        _age += fdt;
        var t = Mathf.Clamp(_age / _duration, 0f, 1f);
        var easeOut = 1f - ((1f - t) * (1f - t));

        if (_flashCore != null)
        {
            var coreAlpha = Mathf.Clamp(1f - (t * 1.9f), 0f, 1f);
            var coreScale = Mathf.Lerp(1.25f, 0.35f, t);
            _flashCore.Scale = new Vector2(coreScale, coreScale);
            _flashCore.Modulate = new Color(1f, 1f, 1f, coreAlpha);
        }

        if (_ring != null)
        {
            var ringScale = Mathf.Lerp(0.42f, _ringMaxScale, easeOut);
            _ring.Scale = new Vector2(ringScale, ringScale);
            _ring.Modulate = new Color(1f, 1f, 1f, 1f - t);
        }

        if (_ring2 != null)
        {
            var ringScale2 = Mathf.Lerp(0.30f, _ringMaxScale * 0.78f, easeOut);
            _ring2.Scale = new Vector2(ringScale2, ringScale2);
            _ring2.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(1f - (t * 1.15f), 0f, 1f));
        }

        if (_isChomp && _chompTop != null && _chompBottom != null)
        {
            // 上下牙印迅速合拢咬死再淡出
            var snap = Mathf.Clamp(t * 2.8f, 0f, 1f);
            var gap = Mathf.Lerp(11f, 2.5f, snap * snap);
            _chompTop.Position = new Vector2(0f, -gap);
            _chompBottom.Position = new Vector2(0f, gap);
            var alpha = t < 0.45f ? 1f : Mathf.Clamp((1f - t) / 0.55f, 0f, 1f);
            _chompTop.Modulate = new Color(1f, 1f, 1f, alpha);
            _chompBottom.Modulate = new Color(1f, 1f, 1f, alpha);
        }

        if (_isCrescent && _crescent != null)
        {
            var cs = Mathf.Lerp(0.65f, 1.55f, easeOut);
            _crescent.Scale = new Vector2(cs, cs);
            _crescent.Position = new Vector2(easeOut * 14f, 0f);
            _crescent.Modulate = new Color(1f, 1f, 1f, 1f - t);
        }

        var drag = Mathf.Exp(-4.2f * fdt);
        for (var i = 0; i < _sparks.Count; i++)
        {
            var (node, vel, baseScale) = _sparks[i];
            vel *= drag;
            node.Position += vel * fdt;
            var s = baseScale * (1f - (t * 0.65f));
            node.Scale = new Vector2(s, s);
            node.Modulate = new Color(1f, 1f, 1f, 1f - t);
            _sparks[i] = (node, vel, baseScale);
        }
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_root))
            _root.QueueFree();
    }

    private void AddRadialSparks(int count, float centerAngle, float minSpeed, float maxSpeed, float baseSize, Color colorA, Color colorB, bool fullCircle)
    {
        for (var i = 0; i < count; i++)
        {
            var u = count <= 1 ? 0.5f : i / (float)(count - 1);
            var angle = fullCircle
                ? (i * Mathf.Tau / count) + 0.18f
                : centerAngle + ((u - 0.5f) * 2.2f);
            var speed = Mathf.Lerp(minSpeed, maxSpeed, (i % 3) / 2f);
            var size = baseSize + ((i % 2) * 1.3f);
            var poly = new Polygon2D
            {
                Color = i % 2 == 0 ? colorA : colorB,
                Polygon = MakeDiamond(size)
            };
            _root.AddChild(poly);
            _sparks.Add((poly, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed, 1f));
        }
    }

    private static Vector2[] MakeDiamond(float r) =>
    [
        new(0f, -r),
        new(r, 0f),
        new(0f, r),
        new(-r, 0f)
    ];

    private static Vector2[] MakeFangRow(bool top)
    {
        var dir = top ? 1f : -1f;
        return
        [
            new(-11f, -2f * dir),
            new(-7f, 4.5f * dir),
            new(-3f, -1f * dir),
            new(0f, 5.5f * dir),
            new(3f, -1f * dir),
            new(7f, 4.5f * dir),
            new(11f, -2f * dir),
            new(8f, -4f * dir),
            new(-8f, -4f * dir)
        ];
    }

    private static Vector2[] MakeCrescent(float outer, float inner)
    {
        const int segs = 8;
        var pts = new Vector2[(segs + 1) * 2];
        for (var i = 0; i <= segs; i++)
        {
            var a = Mathf.Lerp(-1.15f, 1.15f, i / (float)segs);
            pts[i] = new Vector2(Mathf.Cos(a) * outer, Mathf.Sin(a) * outer);
        }

        for (var i = 0; i <= segs; i++)
        {
            var a = Mathf.Lerp(1.15f, -1.15f, i / (float)segs);
            pts[segs + 1 + i] = new Vector2((Mathf.Cos(a) * inner) - 3f, Mathf.Sin(a) * inner);
        }

        return pts;
    }

    private static Vector2[] MakeRing(float outer, float inner)
    {
        const int segs = 12;
        var pts = new Vector2[(segs + 1) * 2];
        for (var i = 0; i <= segs; i++)
        {
            var a = i * Mathf.Tau / segs;
            pts[i] = new Vector2(Mathf.Cos(a) * outer, Mathf.Sin(a) * outer);
        }

        for (var i = 0; i <= segs; i++)
        {
            var a = (segs - i) * Mathf.Tau / segs;
            pts[segs + 1 + i] = new Vector2(Mathf.Cos(a) * inner, Mathf.Sin(a) * inner);
        }

        return pts;
    }
}
