using SlimFramework;
using SlimFramework.GodotAdapter;
using SlimFramework.Resources;

namespace SlimFramework.NodePool;

/// <summary>
/// 可选 Godot 场景节点对象池插件。
/// 游戏在 <c>base.Configure</c> 之后 <c>Use</c>，不进 SlimBootstrap 默认列表。
/// </summary>
public sealed class NodePoolPlugin : IPlugin
{
    private readonly int _defaultMaxPerScene;

    public NodePoolPlugin(int defaultMaxPerScene = 64)
    {
        if (defaultMaxPerScene < 0)
            throw new ArgumentOutOfRangeException(nameof(defaultMaxPerScene), defaultMaxPerScene, "单场景默认池上限不能为负数。");
        _defaultMaxPerScene = defaultMaxPerScene;
    }

    public string Id => "node-pool";

    public void Register(SlimApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (app.Get<IAssetLoader>() is not GodotAssetLoader assets)
            throw new InvalidOperationException("节点对象池需要已经 Add 的 GodotAssetLoader。");

        app.Add(new NodePoolModule(assets, _defaultMaxPerScene));
    }
}
