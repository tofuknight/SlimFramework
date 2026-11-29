using Godot;
using SlimFramework.CutoutSkeleton;
using Xunit;

namespace SlimFramework.Tests;

public sealed class CutoutSkeletonTests
{
    private static CutoutBoneDefinition[] BaseBones() =>
    [
        new CutoutBoneDefinition { Name = "SpineFront" },
        new CutoutBoneDefinition { Name = "SpineTail", Parent = "SpineFront", Position = new Vector2(-16f, 0f) },
    ];

    private static CutoutSkinDefinition ValidSkin() => new()
    {
        Vertices = [new Vector2(-10f, -5f), new Vector2(10f, -5f), new Vector2(10f, 5f), new Vector2(-10f, 5f)],
        Bones =
        [
            new CutoutSkinBone { Name = "SpineFront", Weights = [0.2f, 1f, 1f, 0.2f] },
            new CutoutSkinBone { Name = "SpineTail", Weights = [0.8f, 0f, 0f, 0.8f] },
        ],
    };

    [Fact]
    public void Plugin_RegistersModuleWithoutOtherDependencies()
    {
        using var app = new SlimApp();
        var plugin = new CutoutSkeletonPlugin();
        Assert.Equal("cutout-skeleton", plugin.Id);

        app.Use(plugin);
        app.Init();
        Assert.NotNull(app.Get<CutoutSkeletonModule>());
        app.Shutdown();
    }

    [Fact]
    public void Validate_AcceptsSkinnedSlotsAndExtendedSpineSine()
    {
        var def = new CutoutRigDefinition
        {
            Bones = BaseBones(),
            Slots =
            [
                new CutoutSlotDefinition { Id = "Body", Skin = ValidSkin() },
                new CutoutSlotDefinition { Id = "Head", Bone = "SpineFront" },
            ],
            SpineSine = new SpineSineDefinition
            {
                BoneNames = ["SpineFront", "SpineTail"],
                AmplitudeScales = [0f, 1.2f],
                ScaleXAmplitudes = [-0.1f, 0.65f],
            },
        };

        CutoutRig.Validate(def, "FishRig");
    }

    [Fact]
    public void Validate_RejectsInvalidSkinAndSineDefinitions()
    {
        // 顶点不足 3 个
        var tooFewVerts = new CutoutRigDefinition
        {
            Bones = BaseBones(),
            Slots =
            [
                new CutoutSlotDefinition
                {
                    Id = "Body",
                    Skin = new CutoutSkinDefinition
                    {
                        Vertices = [Vector2.Zero, Vector2.Right],
                        Bones = [new CutoutSkinBone { Name = "SpineFront", Weights = [1f, 1f] }],
                    },
                },
            ],
        };
        Assert.Throws<ArgumentException>(() => CutoutRig.Validate(tooFewVerts, "Rig"));

        // UV 含 NaN
        var badUv = new CutoutRigDefinition
        {
            Bones = BaseBones(),
            Slots =
            [
                new CutoutSlotDefinition
                {
                    Id = "Body",
                    Skin = new CutoutSkinDefinition
                    {
                        Vertices = [Vector2.Zero, Vector2.Right, Vector2.Down],
                        Uv = [Vector2.Zero, new Vector2(float.NaN, 0f), Vector2.Down],
                        Bones = [new CutoutSkinBone { Name = "SpineFront", Weights = [1f, 1f, 1f] }],
                    },
                },
            ],
        };
        Assert.Throws<ArgumentException>(() => CutoutRig.Validate(badUv, "Rig"));

        // 权重为负
        var negativeWeight = new CutoutRigDefinition
        {
            Bones = BaseBones(),
            Slots =
            [
                new CutoutSlotDefinition
                {
                    Id = "Body",
                    Skin = new CutoutSkinDefinition
                    {
                        Vertices = [Vector2.Zero, Vector2.Right, Vector2.Down],
                        Bones = [new CutoutSkinBone { Name = "SpineFront", Weights = [1f, -0.1f, 1f] }],
                    },
                },
            ],
        };
        Assert.Throws<ArgumentException>(() => CutoutRig.Validate(negativeWeight, "Rig"));

        // ScaleXAmplitudes >= 1
        var badScaleX = new CutoutRigDefinition
        {
            Bones = BaseBones(),
            Slots = [new CutoutSlotDefinition { Id = "Head", Bone = "SpineFront" }],
            SpineSine = new SpineSineDefinition
            {
                BoneNames = ["SpineFront", "SpineTail"],
                ScaleXAmplitudes = [0f, 1f],
            },
        };
        Assert.Throws<ArgumentException>(() => CutoutRig.Validate(badScaleX, "Rig"));

        // AmplitudeScales 长度不匹配
        var badScalesLen = new CutoutRigDefinition
        {
            Bones = BaseBones(),
            Slots = [new CutoutSlotDefinition { Id = "Head", Bone = "SpineFront" }],
            SpineSine = new SpineSineDefinition
            {
                BoneNames = ["SpineFront", "SpineTail"],
                AmplitudeScales = [1f],
            },
        };
        Assert.Throws<ArgumentException>(() => CutoutRig.Validate(badScalesLen, "Rig"));
    }

    [Fact]
    public void UvFromBounds_OffsetsFromMinimumCorner()
    {
        var verts = new[]
        {
            new Vector2(-10f, -4f),
            new Vector2(20f, -4f),
            new Vector2(20f, 12f),
        };

        var uv = CutoutRig.UvFromBounds(verts);

        Assert.Equal(new Vector2(0f, 0f), uv[0]);
        Assert.Equal(new Vector2(30f, 0f), uv[1]);
        Assert.Equal(new Vector2(30f, 16f), uv[2]);
    }
}
