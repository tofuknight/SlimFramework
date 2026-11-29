using Google.Protobuf;
using SlimFramework.Contracts.Resource.V1;
using SlimFramework.Resources;
using SlimFramework.Tools.AssetCatalogTool;
using Xunit;

namespace SlimFramework.Tests;

public sealed class ResourceCatalogAndAssetToolTests
{
    private sealed class FakeAssetLoader : IAssetLoader
    {
        public List<string> LoadedKeys { get; } = new();

        public T Load<T>(string path) where T : class
        {
            LoadedKeys.Add(path);
            return (T)(object)$"asset:{path}";
        }

        public void Release(string path) { }
    }

    [Fact]
    public void ResourceCatalog_ParsesLookupsAndLoadKeyRules()
    {
        var msg = new ResourceRefCatalog();
        msg.Refs[1] = new ResourceRef { RefKey = 1, Constant = "UiClick", Uid = "uid://click", Path = "res://click.wav" };
        msg.Refs[2] = new ResourceRef { RefKey = 2, Constant = "", Uid = "   ", Path = "res://unnamed_a.png" };
        msg.Refs[3] = new ResourceRef { RefKey = 3, Constant = "", Uid = "", Path = "res://unnamed_b.png" };

        var catalog = ResourceCatalog.Parse(msg.ToByteArray());
        Assert.Equal(3, catalog.Count);

        Assert.True(catalog.TryGet(1, out var byKey));
        Assert.Equal("uid://click", byKey.LoadKey);
        Assert.True(catalog.TryGet("UiClick", out var byName));
        Assert.Equal(1, byName.RefKey);
        Assert.False(catalog.TryGet("uiclick", out _));
        Assert.False(catalog.TryGet("", out _));

        Assert.True(catalog.TryGet(2, out var unnamed));
        Assert.Equal("res://unnamed_a.png", unnamed.LoadKey);

        var loader = new FakeAssetLoader();
        Assert.Equal("asset:uid://click", loader.Load<string>(catalog, "UiClick"));
        Assert.Equal("asset:res://unnamed_a.png", loader.Load<string>(catalog, 2));
        Assert.Throws<KeyNotFoundException>(() => loader.Load<string>(catalog, 999));
        Assert.Throws<KeyNotFoundException>(() => loader.Load<string>(catalog, "Unknown"));
    }

    [Fact]
    public void ResourceCatalog_RejectsInvalidData()
    {
        var mismatched = new ResourceRefCatalog();
        mismatched.Refs[1] = new ResourceRef { RefKey = 2, Constant = "A", Path = "res://a.tres" };
        Assert.Throws<InvalidDataException>(() => ResourceCatalog.Parse(mismatched.ToByteArray()));

        var duplicateConstant = new ResourceRefCatalog();
        duplicateConstant.Refs[1] = new ResourceRef { RefKey = 1, Constant = "Same", Path = "res://a.tres" };
        duplicateConstant.Refs[2] = new ResourceRef { RefKey = 2, Constant = "Same", Path = "res://b.tres" };
        Assert.Throws<InvalidDataException>(() => ResourceCatalog.Parse(duplicateConstant.ToByteArray()));

        var paddedConstant = new ResourceRefCatalog();
        paddedConstant.Refs[1] = new ResourceRef { RefKey = 1, Constant = " Bad", Path = "res://a.tres" };
        Assert.Throws<InvalidDataException>(() => ResourceCatalog.Parse(paddedConstant.ToByteArray()));

        var emptyAddress = new ResourceRefCatalog();
        emptyAddress.Refs[1] = new ResourceRef { RefKey = 1, Constant = "NoAddr", Uid = " ", Path = "" };
        Assert.Throws<InvalidDataException>(() => ResourceCatalog.Parse(emptyAddress.ToByteArray()));
    }

    [Fact]
    public void AssetManifestAndConstantsWriter_ProducesDeterministicOutput_AndValidatesIdentifiers()
    {
        const string json = """
        [
          { "ref_key": 20, "constant": "BgmMain", "uid": "uid://bgm", "path": "res://bgm.ogg" },
          { "ref_key": 10, "constant": "", "uid": "", "path": "res://anon.png" }
        ]
        """;

        var entries = AssetManifest.Read(json);
        var bytes1 = AssetManifest.ToCatalogBytes(entries);
        var bytes2 = AssetManifest.ToCatalogBytes(entries);
        Assert.Equal(bytes1, bytes2);

        CSharpIdentifiers.ValidateNamespace("MyGame.Assets");
        CSharpIdentifiers.ValidateClassName("AssetKeys");
        CSharpIdentifiers.ValidateConstants(entries, "AssetKeys");

        var code = ConstantsWriter.Write(entries, "MyGame.Assets", "AssetKeys");
        Assert.Contains("public const int BgmMain = 20;", code);
        Assert.DoesNotContain("\r\n", code);

        var badEntries = AssetManifest.Read("""[{ "ref_key": 1, "constant": "class", "path": "res://a.png" }]""");
        Assert.Throws<AssetCatalogException>(() => CSharpIdentifiers.ValidateConstants(badEntries, "AssetKeys"));
        Assert.Throws<AssetCatalogException>(() => AssetManifest.Read("""[{ "ref_key": 1, "unknown": "x", "path": "res://a.png" }]"""));
    }

    [Fact]
    public void GodotProjectCheck_ReadsOnlyRemapSectionUidFromImportFile()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "slim_check_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        try
        {
            File.WriteAllText(Path.Combine(tempRoot, "project.godot"), "[application]\n");
            var assetPath = Path.Combine(tempRoot, "hero.glb");
            File.WriteAllText(assetPath, "stub");
            File.WriteAllText(assetPath + ".import", """
                [remap]
                importer="scene"
                uid="uid://hero_main"

                [deps]
                source_file="res://hero.glb"

                [params]
                _subresources={"materials":{"mat":{"uid":"uid://dep_material"}}}
                """);

            var entries = AssetManifest.Read("""
                [{ "ref_key": 1, "constant": "Hero", "uid": "uid://hero_main", "path": "res://hero.glb" }]
                """);
            GodotProjectCheck.Check(tempRoot, entries);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }
}
