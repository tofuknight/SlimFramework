using SlimFramework;

namespace SlimFramework.SceneTransition;

/// <summary>
/// 可选场景切换与淡入淡出过渡插件。
/// 游戏在 <c>base.Configure</c> 之后 <c>Use</c>，不进 SlimBootstrap 默认列表。
/// </summary>
public sealed class SceneTransitionPlugin : IPlugin
{
    private readonly float _defaultFadeSeconds;
    private readonly bool _clearUiOnTransition;

    public SceneTransitionPlugin(float defaultFadeSeconds = 0.25f, bool clearUiOnTransition = true)
    {
        TransitionStepper.ValidateDuration(defaultFadeSeconds, nameof(defaultFadeSeconds));
        _defaultFadeSeconds = defaultFadeSeconds;
        _clearUiOnTransition = clearUiOnTransition;
    }

    public string Id => "scene-transition";

    public void Register(SlimApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.Add(new SceneTransitionModule(_defaultFadeSeconds, _clearUiOnTransition));
    }
}
