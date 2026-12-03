using Godot;
using SlimFramework.CutoutSkeleton;
using SlimFramework.CutoutSkeletonDemo.Simulation;

namespace SlimFramework.CutoutSkeletonDemo;

/// <summary>
/// 正式的青金清洁鱼。60×32 是对战和换装的默认皮，98×52 是换装特写。
/// 裁切和轴点都是源图像素。每张部件 PNG 带 1px 透明边，左上角是 pngOrigin，可以是负数。
/// 槽位按居中精灵摆：左上角落在 pngOrigin，不能把 PNG 左上角当成裁切原点，也不改高度。
/// 臀鳍和小后背鳍都挂在已有的 SpineTail 上。没有单独的腹鳍，也没有背肌条。
/// </summary>
internal static class CleanerFish
{
    public const string SpeciesName = "Cleaner";

    public const string DisplayName = "清洁鱼";

    public const string GameId = "60x32";

    public const string CloseupId = "98x52";

    public const string SlotAnal = "Anal";

    public const string SlotFinlet = "Finlet";

    public const float LabScale = 4f;

    public const float CombatScale = 2f;

    /// <summary>
    /// 清洁鱼专用的局部 Scale.X 缩短量，和 <see cref="OpenOceanFish.SineBones"/> 对齐。
    /// 头部和前躯干保持 0，避免父级缩放连乘压扁头和尾鳍；背鳍/胸鳍保持 0，避免相位错位抖动。
    /// </summary>
    public static readonly float[] SineScaleX = [0f, 0f, 0.06f, 0.18f, 0.42f, 0f, 0f];

    private static CleanerSlice? _game;

    private static CleanerSlice? _closeup;

    public static CleanerSlice Game => _game ??= CleanerSlice.Load("res://Art/Cleaner/60x32");

    public static CleanerSlice Closeup => _closeup ??= CleanerSlice.Load("res://Art/Cleaner/98x52");

    public static CutoutRigDefinition Definition(CleanerSlice slice, float sineFrequencyHz = OpenOceanFish.SineFrequency)
    {
        ArgumentNullException.ThrowIfNull(slice);
        return new CutoutRigDefinition
        {
            Bones = slice.Bones,
            Slots =
            [
                OpenOceanFish.SkinSlot(OpenOceanFish.SlotBody, -5, slice.Texture(OpenOceanFish.SlotBody), slice.BodySkin),
                OpenOceanFish.Slot(OpenOceanFish.SlotTail, OpenOceanFish.BoneTail, slice.SlotPosition(OpenOceanFish.SlotTail), 1, slice.Texture(OpenOceanFish.SlotTail)),
                OpenOceanFish.Slot(SlotAnal, OpenOceanFish.BoneSpineTail, slice.SlotPosition(SlotAnal), 2, slice.Texture(SlotAnal)),
                OpenOceanFish.Slot(OpenOceanFish.SlotPectoral, OpenOceanFish.BonePectoral, slice.SlotPosition(OpenOceanFish.SlotPectoral), 3, slice.Texture(OpenOceanFish.SlotPectoral)),
                OpenOceanFish.Slot(OpenOceanFish.SlotDorsal, OpenOceanFish.BoneDorsal, slice.SlotPosition(OpenOceanFish.SlotDorsal), 4, slice.Texture(OpenOceanFish.SlotDorsal)),
                OpenOceanFish.Slot(SlotFinlet, OpenOceanFish.BoneSpineTail, slice.SlotPosition(SlotFinlet), 5, slice.Texture(SlotFinlet)),
                OpenOceanFish.Slot(OpenOceanFish.SlotHead, OpenOceanFish.BoneHead, slice.SlotPosition(OpenOceanFish.SlotHead), 6, slice.Texture(OpenOceanFish.SlotHead)),
                OpenOceanFish.Slot(OpenOceanFish.SlotJaw, OpenOceanFish.BoneJaw, slice.SlotPosition(OpenOceanFish.SlotJaw), 7, slice.Texture(OpenOceanFish.SlotJaw))
            ],
            SpineSine = new SpineSineDefinition
            {
                BoneNames = OpenOceanFish.SineBones,
                AmplitudeRadians = OpenOceanFish.SineAmplitude,
                FrequencyHz = sineFrequencyHz,
                PhaseStepRadians = OpenOceanFish.SinePhaseStep,
                AmplitudeScales = OpenOceanFish.SineAmplitudeScales,
                ScaleXAmplitudes = SineScaleX
            }
        };
    }

    /// <summary>
    /// 按统一属性表调整清洁鱼的整体体型与各部位比例（含特征变异修饰，零硬编码特征分支）。
    /// 部位缩放只写在槽位节点上并同步保持枢轴对齐，不干扰 Bone2D 的正弦缩放。
    /// </summary>
    public static void ApplyGeneMorphology(CutoutRig rig, StatSheet stats)
    {
        ArgumentNullException.ThrowIfNull(rig);
        ArgumentNullException.ThrowIfNull(stats);

        rig.SetUniformScale(stats.Get(StatId.UniformScale));

        // 躯干厚薄：同步缩放蒙皮 Y 与背/胸/臀/小后背鳍的纵坐标，避免脱节
        var bodyThickness = stats.Get(StatId.BodyThickness);
        var bodyPoly = rig.GetSkinnedSlot(OpenOceanFish.SlotBody);
        bodyPoly.Scale = new Vector2(1f, bodyThickness);

        ScaleBoneRestY(rig, OpenOceanFish.BoneDorsal, bodyThickness);
        ScaleBoneRestY(rig, OpenOceanFish.BonePectoral, bodyThickness);

        // 嘴部与头部
        var headX = stats.Get(StatId.HeadScaleX);
        var headY = Mathf.Clamp(Mathf.Lerp(1f, bodyThickness, 0.55f), 0.88f, 1.22f);
        ScaleSpriteAroundPivot(rig.GetSlot(OpenOceanFish.SlotHead), new Vector2(headX, headY));

        var jawX = stats.Get(StatId.JawScaleX);
        var jawY = stats.Get(StatId.JawScaleY);
        ScaleSpriteAroundPivot(rig.GetSlot(OpenOceanFish.SlotJaw), new Vector2(jawX, jawY));

        // 尾鳍大小
        var tailScale = stats.Get(StatId.TailScale);
        ScaleSpriteAroundPivot(rig.GetSlot(OpenOceanFish.SlotTail), new Vector2(tailScale, tailScale));

        // 背鳍、胸鳍、臀鳍、小后背鳍
        var finScale = stats.Get(StatId.FinScale);
        ScaleSpriteAroundPivot(rig.GetSlot(OpenOceanFish.SlotDorsal), new Vector2(finScale, finScale));
        ScaleSpriteAroundPivot(rig.GetSlot(OpenOceanFish.SlotPectoral), new Vector2(finScale, finScale));

        // 臀鳍与小后背鳍挂在 SpineTail 中线上，绕各自鳍根缩放并贴合躯干厚薄
        var spineTail = Game.ImagePoint(OpenOceanFish.BoneSpineTail);
        ScaleFinOnMidlineBone(rig.GetSlot(SlotAnal), Game.Pivot(SlotAnal) - spineTail, bodyThickness, finScale);
        ScaleFinOnMidlineBone(rig.GetSlot(SlotFinlet), Game.Pivot(SlotFinlet) - spineTail, bodyThickness, finScale);
    }

    private static void ScaleSpriteAroundPivot(Sprite2D sprite, Vector2 scale)
    {
        sprite.Position = new Vector2(sprite.Position.X * scale.X, sprite.Position.Y * scale.Y);
        sprite.Scale = scale;
    }

    private static void ScaleBoneRestY(CutoutRig rig, string boneName, float yScale)
    {
        var bone = rig.GetBone(boneName);
        bone.Position = new Vector2(bone.Position.X, bone.Position.Y * yScale);
        bone.Rest = bone.Transform;
    }

    private static void ScaleFinOnMidlineBone(Sprite2D sprite, Vector2 rootLocal, float bodyThickness, float finScale)
    {
        var fromRoot = sprite.Position - rootLocal;
        var scaledRoot = new Vector2(rootLocal.X, rootLocal.Y * bodyThickness);
        sprite.Position = scaledRoot + (fromRoot * finScale);
        sprite.Scale = new Vector2(finScale, finScale);
    }
}

/// <summary>一份分辨率的切片。运行时只读清单和 PNG，不重切。</summary>
internal sealed class CleanerSlice
{
    private readonly Dictionary<string, Vector2> _pngOrigin;
    private readonly Dictionary<string, Vector2> _pivot;
    private readonly Dictionary<string, Vector2> _cropSize;
    private readonly Dictionary<string, string> _partBones;
    private readonly Dictionary<string, Vector2> _imagePoints;
    private readonly Dictionary<string, Texture2D> _textures;

    private CleanerSlice(
        string id,
        Dictionary<string, Vector2> pngOrigin,
        Dictionary<string, Vector2> pivot,
        Dictionary<string, Vector2> cropSize,
        Dictionary<string, string> partBones,
        Dictionary<string, Vector2> imagePoints,
        Dictionary<string, Texture2D> textures,
        IReadOnlyList<CutoutBoneDefinition> bones,
        CutoutSkinDefinition bodySkin,
        bool jawHingeIsOutsideOpaque)
    {
        Id = id;
        _pngOrigin = pngOrigin;
        _pivot = pivot;
        _cropSize = cropSize;
        _partBones = partBones;
        _imagePoints = imagePoints;
        _textures = textures;
        Bones = bones;
        BodySkin = bodySkin;
        JawHingeIsOutsideOpaque = jawHingeIsOutsideOpaque;
    }

    public string Id { get; }

    public IReadOnlyList<CutoutBoneDefinition> Bones { get; }

    public CutoutSkinDefinition BodySkin { get; }

    /// <summary>不到半个源像素。4 倍采样的中心仍落在原来的纹素上，最近邻却不再在接缝处露出底。</summary>
    private const float OverlapTexels = 0.35f;

    /// <summary>98×52 的下颌轴点落在归头部的口裂上，下颌贴图这一格是透明的。不能收到不透明包围盒上。</summary>
    public bool JawHingeIsOutsideOpaque { get; }

    public Texture2D Texture(string part) => _textures[part];

    public Vector2 PngOrigin(string part) => _pngOrigin[part];

    public Vector2 Pivot(string part) => _pivot[part];

    public Vector2 CropSize(string part) => _cropSize[part];

    public Vector2 ImagePoint(string bone) => _imagePoints[bone];

    /// <summary>
    /// 居中精灵的局部位置。源像素 S 的左上角落到骨架上的 S。
    /// 头和下颌再向身体重叠不到半个像素，摆动时最近邻才不会在鳃线空出一列。
    /// </summary>
    public Vector2 SlotPosition(string part)
    {
        var bone = _partBones[part];
        var size = _textures[part].GetSize();
        var position = _pngOrigin[part] - _imagePoints[bone] + (size * 0.5f);
        if (part == OpenOceanFish.SlotHead || part == OpenOceanFish.SlotJaw)
            position.X -= OverlapTexels;
        return position;
    }

    public static CleanerSlice Load(string directory)
    {
        var text = Godot.FileAccess.GetFileAsString(directory + "/manifest.json");
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException($"读不到清洁鱼切片表：{directory}。");
        var root = Json.ParseString(text).AsGodotDictionary();
        var id = root["id"].AsString();
        var parts = root["parts"].AsGodotDictionary();
        var pngOrigin = new Dictionary<string, Vector2>();
        var pivot = new Dictionary<string, Vector2>();
        var cropSize = new Dictionary<string, Vector2>();
        var textures = new Dictionary<string, Texture2D>();
        var bodyWidth = 0;
        var bodyHeight = 0;
        var jawOutside = false;
        foreach (var key in parts.Keys)
        {
            var name = key.AsString();
            var part = parts[key].AsGodotDictionary();
            var texture = LoadTexture(directory + "/" + part["file"].AsString());
            var image = ReadPixels(texture, name);
            RejectLegacyColors(image, name);
            var origin = Point(part["pngOrigin"]);
            var crop = part["crop"].AsGodotArray();
            var size = new Vector2(Number(crop[2]), Number(crop[3]));
            if (image.GetWidth() != size.X + 2 || image.GetHeight() != size.Y + 2)
                throw new InvalidOperationException($"{id} 的 {name} 没有保住 1px 透明边。");
            textures[name] = texture;
            pngOrigin[name] = origin;
            pivot[name] = Point(part["pivot"]);
            cropSize[name] = size;
            if (name == OpenOceanFish.SlotBody)
            {
                bodyWidth = image.GetWidth();
                bodyHeight = image.GetHeight();
            }
            if (name == OpenOceanFish.SlotJaw)
                jawOutside = JawHingeIsClear(image, pivot[name] - origin);
        }

        if (bodyWidth < 3 || bodyHeight < 3)
            throw new InvalidOperationException($"{id} 没有身体。");

        var bodyPivot = pivot[OpenOceanFish.SlotBody];
        var imagePoints = new Dictionary<string, Vector2>
        {
            [OpenOceanFish.BoneSpineFront] = bodyPivot,
            [OpenOceanFish.BoneHead] = pivot[OpenOceanFish.SlotHead],
            [OpenOceanFish.BoneJaw] = pivot[OpenOceanFish.SlotJaw],
            [OpenOceanFish.BoneRidge] = pivot[OpenOceanFish.SlotDorsal],
            [OpenOceanFish.BoneDorsal] = pivot[OpenOceanFish.SlotDorsal],
            [OpenOceanFish.BonePectoral] = pivot[OpenOceanFish.SlotPectoral],
            [OpenOceanFish.BoneSpineMid] = new Vector2((bodyPivot.X + pivot[CleanerFish.SlotAnal].X) * 0.5f, bodyPivot.Y),
            [OpenOceanFish.BoneSpineTail] = new Vector2(pivot[CleanerFish.SlotAnal].X, bodyPivot.Y),
            [OpenOceanFish.BoneTail] = pivot[OpenOceanFish.SlotTail]
        };
        var partBones = new Dictionary<string, string>
        {
            [OpenOceanFish.SlotHead] = OpenOceanFish.BoneHead,
            [OpenOceanFish.SlotJaw] = OpenOceanFish.BoneJaw,
            [OpenOceanFish.SlotDorsal] = OpenOceanFish.BoneDorsal,
            [OpenOceanFish.SlotPectoral] = OpenOceanFish.BonePectoral,
            [OpenOceanFish.SlotTail] = OpenOceanFish.BoneTail,
            [CleanerFish.SlotAnal] = OpenOceanFish.BoneSpineTail,
            [CleanerFish.SlotFinlet] = OpenOceanFish.BoneSpineTail
        };
        var bones = new List<CutoutBoneDefinition>
        {
            Bone(OpenOceanFish.BoneSpineFront, null, imagePoints),
            Bone(OpenOceanFish.BoneHead, OpenOceanFish.BoneSpineFront, imagePoints),
            Bone(OpenOceanFish.BoneJaw, OpenOceanFish.BoneHead, imagePoints),
            Bone(OpenOceanFish.BoneRidge, OpenOceanFish.BoneSpineFront, imagePoints),
            Bone(OpenOceanFish.BoneDorsal, OpenOceanFish.BoneSpineFront, imagePoints),
            Bone(OpenOceanFish.BonePectoral, OpenOceanFish.BoneSpineFront, imagePoints),
            Bone(OpenOceanFish.BoneSpineMid, OpenOceanFish.BoneSpineFront, imagePoints),
            Bone(OpenOceanFish.BoneSpineTail, OpenOceanFish.BoneSpineMid, imagePoints),
            Bone(OpenOceanFish.BoneTail, OpenOceanFish.BoneSpineTail, imagePoints)
        };
        return new CleanerSlice(
            id,
            pngOrigin,
            pivot,
            cropSize,
            partBones,
            imagePoints,
            textures,
            bones,
            Skin(
                bodyWidth,
                bodyHeight,
                pngOrigin[OpenOceanFish.SlotBody],
                bodyPivot,
                imagePoints,
                pivot[OpenOceanFish.SlotHead].X - 4f,
                pngOrigin[CleanerFish.SlotFinlet].X - 2f,
                pngOrigin[CleanerFish.SlotFinlet].X + textures[CleanerFish.SlotFinlet].GetWidth() + 2f),
            jawOutside);
    }

    private static bool JawHingeIsClear(Image image, Vector2 texel)
    {
        if (texel.X < 0f || texel.Y < 0f || texel.X >= image.GetWidth() || texel.Y >= image.GetHeight())
            return true;
        return image.GetPixel((int)texel.X, (int)texel.Y).A <= 0.1f;
    }

    private static CutoutBoneDefinition Bone(string name, string? parent, Dictionary<string, Vector2> imagePoints)
    {
        var local = parent == null ? Vector2.Zero : imagePoints[name] - imagePoints[parent];
        return new CutoutBoneDefinition
        {
            Name = name,
            Parent = parent,
            Position = local,
            Rotation = 0f,
            Length = 12f
        };
    }

    /// <summary>
    /// 身体用整张贴图的矩形，沿 X 加密顶点。断开的补色像素也在这张图里。
    /// 透明边不显形。静息时顶点落在源图格子上，和居中精灵同一套坐标。
    /// 鳃线往后几像素整段绑在脊柱前段上，和刚性的头一起动，避免 60×32 在最近邻下空出一列。
    /// 小后背鳍那一段整段绑在尾段上，和挂在同一根骨头上的鳍一起动。
    /// </summary>
    private static CutoutSkinDefinition Skin(
        int width,
        int height,
        Vector2 pngOrigin,
        Vector2 anchor,
        Dictionary<string, Vector2> imagePoints,
        float neckLockSourceX,
        float finletLockMinX,
        float finletLockMaxX)
    {
        var xs = new List<int>();
        for (var x = 0; x <= width; x += 2)
            xs.Add(x);
        if (xs[^1] != width)
            xs.Add(width);
        var count = xs.Count * 2;
        var vertices = new Vector2[count];
        var uv = new Vector2[count];
        var index = 0;
        foreach (var x in xs)
        {
            vertices[index] = pngOrigin + new Vector2(x, 0) - anchor;
            uv[index] = new Vector2(x, 0);
            index++;
        }

        for (var i = xs.Count - 1; i >= 0; i--)
        {
            var x = xs[i];
            vertices[index] = pngOrigin + new Vector2(x, height) - anchor;
            uv[index] = new Vector2(x, height);
            index++;
        }

        string[] names =
        [
            OpenOceanFish.BoneSpineFront,
            OpenOceanFish.BoneSpineMid,
            OpenOceanFish.BoneSpineTail,
            OpenOceanFish.BoneTail
        ];
        var radius = Mathf.Max(12f, width * 0.45f);
        var bones = new CutoutSkinBone[names.Length];
        for (var bone = 0; bone < names.Length; bone++)
            bones[bone] = new CutoutSkinBone { Name = names[bone], Weights = new float[count] };

        const float transitionSpan = 6f;
        for (var vertex = 0; vertex < count; vertex++)
        {
            var sum = 0f;
            for (var bone = 0; bone < names.Length; bone++)
            {
                var center = imagePoints[names[bone]].X - anchor.X;
                var weight = Falloff(vertices[vertex].X, center, radius);
                bones[bone].Weights[vertex] = weight;
                sum += weight;
            }

            if (sum <= 0.0001f)
            {
                bones[0].Weights[vertex] = 1f;
            }
            else
            {
                for (var bone = 0; bone < names.Length; bone++)
                    bones[bone].Weights[vertex] /= sum;
            }

            var sourceX = vertices[vertex].X + anchor.X;
            var neckBlend = SmoothStep(neckLockSourceX - transitionSpan, neckLockSourceX, sourceX);
            if (neckBlend > 0f)
            {
                BlendToBone(bones, vertex, targetBone: 0, neckBlend);
                continue;
            }

            var finletBlend = BandBlend(sourceX, finletLockMinX, finletLockMaxX, transitionSpan);
            if (finletBlend > 0f)
                BlendToBone(bones, vertex, targetBone: 2, finletBlend);
        }

        // 只对小后背鳍对应的上沿顶点微抬不到半个像素，不牵连下沿肚皮与臀鳍的贴合。
        var topCount = xs.Count;
        for (var vertex = 0; vertex < topCount; vertex++)
        {
            var sourceX = vertices[vertex].X + anchor.X;
            if (sourceX >= finletLockMinX && sourceX <= finletLockMaxX)
                vertices[vertex] += new Vector2(0f, -OverlapTexels);
        }

        return new CutoutSkinDefinition
        {
            Vertices = vertices,
            Uv = uv,
            Bones = bones
        };
    }

    private static void BlendToBone(CutoutSkinBone[] bones, int vertex, int targetBone, float blend)
    {
        var inv = 1f - blend;
        for (var bone = 0; bone < bones.Length; bone++)
            bones[bone].Weights[vertex] = (bones[bone].Weights[vertex] * inv) + (bone == targetBone ? blend : 0f);
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        var t = Mathf.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    private static float BandBlend(float x, float min, float max, float feather)
    {
        if (x >= min && x <= max)
            return 1f;
        if (x < min)
            return SmoothStep(min - feather, min, x);
        return 1f - SmoothStep(max, max + feather, x);
    }

    private static float Falloff(float x, float center, float radius)
    {
        var t = Mathf.Clamp(1f - (Mathf.Abs(x - center) / radius), 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    private static void RejectLegacyColors(Image image, string part)
    {
        var width = image.GetWidth();
        var height = image.GetHeight();
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var pixel = image.GetPixel(x, y);
                if (pixel.A <= 0.1f)
                    continue;
                var red = Mathf.RoundToInt(pixel.R * 255f);
                var green = Mathf.RoundToInt(pixel.G * 255f);
                var blue = Mathf.RoundToInt(pixel.B * 255f);
                var legacy = (red == 0x5E && green == 0x8C && blue == 0x7A)
                    || (red == 0xA8 && green == 0x74 && blue == 0x3A);
                if (legacy)
                    throw new InvalidOperationException($"清洁鱼的 {part} 用了旧的橄榄或锈色。");
            }
        }
    }

    private static Texture2D LoadTexture(string path)
    {
        var texture = ResourceLoader.Load<Texture2D>(path);
        if (texture == null || texture.GetWidth() <= 0 || texture.GetHeight() <= 0)
            throw new InvalidOperationException($"清洁鱼贴图资源读不出来：{path}。");
        return texture;
    }

    private static Image ReadPixels(Texture2D texture, string part)
    {
        var image = texture.GetImage();
        if (image == null || image.IsEmpty())
            throw new InvalidOperationException($"清洁鱼贴图像素读不出来：{part}。");
        if (image.IsCompressed())
            image.Decompress();
        return image;
    }

    private static Vector2 Point(Variant value)
    {
        var array = value.AsGodotArray();
        return new Vector2(Number(array[0]), Number(array[1]));
    }

    private static float Number(Variant value) =>
        value.VariantType == Variant.Type.Float ? (float)value.AsDouble() : value.AsInt32();
}
