using Godot;

namespace SlimFramework.CutoutSkeletonDemo;

/// <summary>
/// 鱼死亡后化成的可吞噬肉块。会缓慢下沉并轻微漂浮，其他鱼游近撕咬即可吞噬回血。
/// </summary>
internal sealed class MeatChunk
{
    private readonly Node2D _root;
    private readonly float _bobPhase;
    private Vector2 _velocity;
    private float _age;
    private const float MaxLifetime = 28f;

    public MeatChunk(Node parent, Vector2 position, Vector2 impulse, float healAmount, float radius, float bobPhase)
    {
        HealAmount = healAmount;
        Radius = radius;
        _velocity = impulse;
        _bobPhase = bobPhase;

        _root = new Node2D
        {
            Name = "MeatChunk",
            Position = position,
            ZIndex = 0,
            ProcessMode = Node.ProcessModeEnum.Pausable
        };

        // 外层深红轮廓 + 内层粉红肉块 + 白色筋骨点，像素剪影风格清晰可辨
        _root.AddChild(new Polygon2D
        {
            Color = new Color(0.42f, 0.08f, 0.12f),
            Polygon = MakeBlob(radius + 2f)
        });
        _root.AddChild(new Polygon2D
        {
            Color = new Color(0.88f, 0.28f, 0.30f),
            Polygon = MakeBlob(radius)
        });
        _root.AddChild(new Polygon2D
        {
            Color = new Color(0.98f, 0.86f, 0.78f),
            Polygon = MakeBlob(radius * 0.38f, new Vector2(-radius * 0.18f, -radius * 0.12f))
        });

        parent.AddChild(_root);
    }

    public Vector2 Position => _root.Position;

    public float HealAmount { get; }

    public float Radius { get; }

    public bool Consumed { get; private set; }

    public bool Expired => _age >= MaxLifetime;

    public bool Available => !Consumed && !Expired && GodotObject.IsInstanceValid(_root);

    public void Step(double dt, FishArena arena)
    {
        if (!Available)
            return;

        var fdt = (float)dt;
        _age += fdt;
        // 阻尼减速 + 缓慢沉降 + 轻微水流漂移
        _velocity *= Mathf.Exp(-3.2f * fdt);
        var current = arena.WaterCurrentAt(_root.Position) * 0.65f;
        var sink = new Vector2(Mathf.Sin((_age * 2.4f) + _bobPhase) * 9f, 16f) + current;
        var next = _root.Position + ((_velocity + sink) * fdt);
        var min = arena.Bounds.Position + new Vector2(28f, 24f);
        var max = arena.Bounds.End - new Vector2(28f, 22f);
        _root.Position = new Vector2(Mathf.Clamp(next.X, min.X, max.X), Mathf.Clamp(next.Y, min.Y, max.Y));
        _root.Rotation += fdt * 0.45f * (_bobPhase > 3.14f ? 1f : -1f);

        if (_age > MaxLifetime - 4f)
        {
            var fade = Mathf.Clamp((MaxLifetime - _age) / 4f, 0f, 1f);
            _root.Modulate = new Color(1f, 1f, 1f, fade);
        }
    }

    public float Consume()
    {
        if (Consumed)
            return 0f;
        Consumed = true;
        Dispose();
        return HealAmount;
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_root))
            _root.QueueFree();
    }

    private static Vector2[] MakeBlob(float r, Vector2 offset = default) =>
    [
        offset + new Vector2(-r, -r * 0.35f),
        offset + new Vector2(-r * 0.45f, -r * 0.95f),
        offset + new Vector2(r * 0.55f, -r * 0.85f),
        offset + new Vector2(r, -r * 0.15f),
        offset + new Vector2(r * 0.72f, r * 0.82f),
        offset + new Vector2(-r * 0.25f, r * 0.92f),
        offset + new Vector2(-r * 0.92f, r * 0.42f)
    ];
}
