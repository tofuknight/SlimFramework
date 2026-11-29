using SlimFramework;
using SlimFramework.Audio;
using SlimFramework.GodotAdapter;
using SlimFramework.Resources;

namespace SlimFramework.MusicCrossfade;

/// <summary>
/// 可选 BGM 交叉淡化插件。
/// 游戏在 <c>base.Configure</c> 之后 <c>Use</c>，不进 SlimBootstrap 默认列表。
/// 未挂载时，<see cref="IAudio.PlayMusic"/> / <see cref="IAudio.StopMusic"/> 仍为直接切换。
/// </summary>
public sealed class MusicCrossfadePlugin : IPlugin
{
    private readonly float _defaultDurationSeconds;

    public MusicCrossfadePlugin(float defaultDurationSeconds = 1f)
    {
        CrossfadeMixer.ValidateDuration(defaultDurationSeconds);
        _defaultDurationSeconds = defaultDurationSeconds;
    }

    public string Id => "music-crossfade";

    public void Register(SlimApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (app.Get<IAudio>() is not GodotAudio audio)
            throw new InvalidOperationException("BGM 交叉淡化需要已经 Add 的 GodotAudio。");
        if (app.Get<IAssetLoader>() is not GodotAssetLoader assets)
            throw new InvalidOperationException("BGM 交叉淡化需要已经 Add 的 GodotAssetLoader。");

        app.Add(new MusicCrossfadeModule(audio, assets, _defaultDurationSeconds));
    }
}
