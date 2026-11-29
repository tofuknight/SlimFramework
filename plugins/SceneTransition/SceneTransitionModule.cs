using Godot;
using SlimFramework;
using SlimFramework.UI;

namespace SlimFramework.SceneTransition;

/// <summary>
/// 挂在主窗口 <see cref="SceneTree.Root"/> 上的顶层过渡遮罩（<c>Layer = 1024</c>）。
/// 防连点重入，支持淡出、可选清空 <see cref="IUiStack"/>、切场前后回调与淡入。
/// 由于 Godot <see cref="SceneTree.ChangeSceneToFile"/> 在帧末延迟替换场景，
/// <c>onAfterSwitch</c> 与淡入会在同一延迟队列之后触发，确保此时新场景已进树。
/// </summary>
public sealed class SceneTransitionModule : IModule, ITickable
{
    private readonly TransitionStepper _stepper = new();
    private float _defaultFadeSeconds;
    private bool _clearUiOnTransition;
    private SceneTree? _tree;
    private IUiStack? _ui;
    private CanvasLayer? _canvas;
    private ColorRect? _overlay;
    private PendingTransition? _pending;

    public SceneTransitionModule(float defaultFadeSeconds = 0.25f, bool clearUiOnTransition = true)
    {
        TransitionStepper.ValidateDuration(defaultFadeSeconds, nameof(defaultFadeSeconds));
        _defaultFadeSeconds = defaultFadeSeconds;
        _clearUiOnTransition = clearUiOnTransition;
    }

    public float DefaultFadeSeconds
    {
        get => _defaultFadeSeconds;
        set
        {
            TransitionStepper.ValidateDuration(value, nameof(value));
            _defaultFadeSeconds = value;
        }
    }

    public bool ClearUiOnTransition
    {
        get => _clearUiOnTransition;
        set => _clearUiOnTransition = value;
    }

    public Color FadeColor { get; set; } = Colors.Black;

    public TransitionPhase Phase => _stepper.Phase;

    public bool IsTransitioning => _stepper.IsTransitioning;

    public event Action<string>? TransitionStarted;

    public event Action<string>? TransitionCompleted;

    public void Init(SlimApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (Engine.GetMainLoop() is not SceneTree tree)
            throw new InvalidOperationException("SceneTransitionModule 需要在场景树里 Init。");

        _tree = tree;
        app.TryGet(out _ui);

        _canvas = new CanvasLayer
        {
            Name = "SlimSceneTransition",
            Layer = 1024,
            ProcessMode = Node.ProcessModeEnum.Always,
        };
        _overlay = new ColorRect
        {
            Name = "FadeOverlay",
            Color = new Color(FadeColor.R, FadeColor.G, FadeColor.B, 0f),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _overlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _overlay.GrowHorizontal = Control.GrowDirection.Both;
        _overlay.GrowVertical = Control.GrowDirection.Both;
        _canvas.AddChild(_overlay);
        tree.Root.AddChild(_canvas);
    }

    public void Shutdown()
    {
        _stepper.Reset();
        _pending = null;
        if (_canvas != null && GodotObject.IsInstanceValid(_canvas))
        {
            if (_canvas.IsInsideTree())
                _canvas.QueueFree();
            else
                _canvas.Free();
        }

        _canvas = null;
        _overlay = null;
        _tree = null;
        _ui = null;
    }

    /// <summary>
    /// 平滑切换到目标场景。淡出与淡入各耗时 <paramref name="fadeSeconds"/>（默认 <see cref="DefaultFadeSeconds"/>）。
    /// </summary>
    public void TransitionTo(
        string scenePath,
        float? fadeSeconds = null,
        Action? onBeforeSwitch = null,
        Action? onAfterSwitch = null,
        bool? clearUi = null)
    {
        var half = fadeSeconds ?? _defaultFadeSeconds;
        TransitionTo(scenePath, half, half, onBeforeSwitch, onAfterSwitch, clearUi);
    }

    /// <summary>分别指定淡出与淡入时长进行场景切换。</summary>
    public void TransitionTo(
        string scenePath,
        float fadeOutSeconds,
        float fadeInSeconds,
        Action? onBeforeSwitch = null,
        Action? onAfterSwitch = null,
        bool? clearUi = null)
    {
        EnsureInitialized();
        ValidateScenePath(scenePath);
        if (!ResourceLoader.Exists(scenePath))
            throw new FileNotFoundException($"目标场景不存在: {scenePath}", scenePath);

        var switchNow = _stepper.Start(fadeOutSeconds, fadeInSeconds);
        _pending = new PendingTransition(
            scenePath,
            clearUi ?? _clearUiOnTransition,
            onBeforeSwitch,
            onAfterSwitch);

        ApplyOverlay(active: true);
        try
        {
            TransitionStarted?.Invoke(scenePath);
        }
        catch
        {
            AbortTransition();
            throw;
        }

        if (switchNow)
            ExecuteSwitch();
    }

    public void Tick(double delta)
    {
        if (!_stepper.IsTransitioning || _pending == null)
            return;

        var result = _stepper.Step(delta);
        if (result.AlphaChanged)
            ApplyOverlay(active: _stepper.IsTransitioning);

        if (result.ReadyToSwitch)
            ExecuteSwitch();
        else if (result.Completed)
            CompleteTransition();
    }

    private void ExecuteSwitch()
    {
        var pending = _pending;
        if (pending == null || _tree == null)
            return;

        try
        {
            if (pending.ClearUi)
                _ui?.CloseAll();

            pending.OnBeforeSwitch?.Invoke();

            var err = _tree.ChangeSceneToFile(pending.ScenePath);
            if (err != Error.Ok)
                throw new InvalidOperationException($"切换场景失败 {err}: {pending.ScenePath}");

            _stepper.BeginSwitch();
            // ChangeSceneToFile 内部也是 deferred 执行；按 FIFO 排队确保新场景进树后再触发 onAfterSwitch 并淡入。
            Callable.From(() => FinishSwitch(pending)).CallDeferred();
        }
        catch
        {
            AbortTransition();
            throw;
        }
    }

    private void FinishSwitch(PendingTransition expected)
    {
        // 若切场期间模块已 Shutdown（例如宿主是非 Autoload 主场景）或过渡已中止，安全忽略。
        if (!ReferenceEquals(_pending, expected) || _tree == null || _stepper.Phase != TransitionPhase.Switching)
            return;

        try
        {
            expected.OnAfterSwitch?.Invoke();
        }
        catch
        {
            AbortTransition();
            throw;
        }

        if (_stepper.MarkSwitched())
            CompleteTransition();
        else
            ApplyOverlay(active: true);
    }

    private void CompleteTransition()
    {
        var path = _pending?.ScenePath;
        _pending = null;
        ApplyOverlay(active: false);
        if (path != null)
            TransitionCompleted?.Invoke(path);
    }

    private void AbortTransition()
    {
        _stepper.Reset();
        _pending = null;
        ApplyOverlay(active: false);
    }

    private void ApplyOverlay(bool active)
    {
        if (_overlay == null || !GodotObject.IsInstanceValid(_overlay))
            return;

        _overlay.Color = new Color(FadeColor.R, FadeColor.G, FadeColor.B, _stepper.Alpha);
        _overlay.Visible = active && _stepper.Alpha > 0f;
        _overlay.MouseFilter = active ? Control.MouseFilterEnum.Stop : Control.MouseFilterEnum.Ignore;
    }

    private void EnsureInitialized()
    {
        if (_tree == null || _overlay == null)
            throw new InvalidOperationException("SceneTransitionModule 尚未 Init。");
    }

    private static void ValidateScenePath(string scenePath)
    {
        if (string.IsNullOrWhiteSpace(scenePath))
            throw new ArgumentException("场景路径不能为空。", nameof(scenePath));
        if (!scenePath.StartsWith("res://", StringComparison.Ordinal) &&
            !scenePath.StartsWith("uid://", StringComparison.Ordinal))
            throw new ArgumentException("场景路径仅允许 res:// 或 uid://。", nameof(scenePath));
    }

    private sealed class PendingTransition
    {
        public PendingTransition(string scenePath, bool clearUi, Action? onBeforeSwitch, Action? onAfterSwitch)
        {
            ScenePath = scenePath;
            ClearUi = clearUi;
            OnBeforeSwitch = onBeforeSwitch;
            OnAfterSwitch = onAfterSwitch;
        }

        public string ScenePath { get; }
        public bool ClearUi { get; }
        public Action? OnBeforeSwitch { get; }
        public Action? OnAfterSwitch { get; }
    }
}
