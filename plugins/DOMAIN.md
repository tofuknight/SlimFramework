# Plugins

`plugins/` 的写作约束。边界以 [docs/extension-rules.md](../docs/extension-rules.md) 为准，八个插件的取用方式见 [docs/architecture.md](../docs/architecture.md)「全局能力地图」。不要再开一类 Domain。某个插件的特例写在下面的小节里。

## 范围

`plugins/<Name>/`，独立类库，加入 `SlimFramework.sln`。脚手架是 `plugins/<Name>/<Name>.csproj` 和 `<Name>Plugin.cs`。

当前包含以下八个插件。不要把还没落地的功能写成已经有：

| 插件 | Id | 命名空间 | 路径 |
| --- | --- | --- | --- |
| `ClickOutsideClosePlugin` | `click-outside-close` | `SlimFramework.ClickOutsideClose` | `plugins/ClickOutsideClose/` |
| `AsyncAssetsPlugin` | `async-assets` | `SlimFramework.AsyncAssets` | `plugins/AsyncAssets/` |
| `UiLifecyclePlugin` | `ui-lifecycle` | `SlimFramework.UiLifecycle` | `plugins/UiLifecycle/` |
| `CutoutSkeletonPlugin` | `cutout-skeleton` | `SlimFramework.CutoutSkeleton` | `plugins/CutoutSkeleton/` |
| `MusicCrossfadePlugin` | `music-crossfade` | `SlimFramework.MusicCrossfade` | `plugins/MusicCrossfade/` |
| `SchedulerPlugin` | `scheduler` | `SlimFramework.Scheduler` | `plugins/Scheduler/` |
| `NodePoolPlugin` | `node-pool` | `SlimFramework.NodePool` | `plugins/NodePool/` |
| `SceneTransitionPlugin` | `scene-transition` | `SlimFramework.SceneTransition` | `plugins/SceneTransition/` |

`samples/SlimFramework.Demo` 的 `DemoPlugin`（`Id` 为 `demo`）是无头用法样例，不在本目录，也不进默认列表。

## 能依赖 / 不能依赖

可以 `ProjectReference` `SlimFramework`。插件自己的代码用到引擎类型时，再引用 `SlimFramework.Godot`。

禁止引用 `samples/`、`DemoGame`、任何游戏程序集、关卡、剧情。`plugins/Directory.Build.targets` 的 `GuardPluginDoesNotReferenceGame` 拦住路径里带 `sample` / `demogame` 的 `ProjectReference`。其余情况仍然禁止。

`src/SlimFramework` 和 `src/SlimFramework.Godot` 不得反过来引用插件。插件禁止引用游戏。

## 可扩展的公开 API

实现已有的 `IPlugin`：`string Id`、`void Register(SlimApp app)`。不要另做插件基类或注册表。

`Register` 里可以 `app.Add` 模块，或向已经 `Add` 的服务登记扩展（例如 `SaveService.Register`）。不要在 `Register` 里依赖游戏类型。

游戏在自己的 `Configure` 里、`base.Configure` 之后 `app.Use`。禁止把插件写进 `SlimBootstrap.Configure`。没 `Use` 的插件不得改变核心行为。

需要核心尚不存在的钩子时：钩子是框架 PR，未挂插件时行为不变；功能本体仍在 `plugins/`。禁止把实现移进 `src/`。

需要 Godot 的插件只能由 `samples/DemoGame`、`samples/CutoutSkeletonDemo` 或真实游戏 `Use`。`samples/SlimFramework.Demo` 禁止引用这种插件。

新可选能力一次一个插件 PR。明确不做的项（DI、Manager、MVVM、玩法系统、`Command` / `Query` / `Architecture`）见 [docs/gap-backlog.md](../docs/gap-backlog.md)。

## 不变量

- `Id` 不能为空。`Use` 发生在 `Init` 之前。
- 插件不会自动进入 `SlimBootstrap`。游戏必须自己 `Use`。
- 未挂插件时：资源仍是同步 `Load` / `Release`，页面仍只有打开和关闭，点在页面矩形外不会 `CloseTop`，BGM 仍是直接切换。
- 公开 API 英文 PascalCase。中文只在注释和文档。
- 本目录禁止引用游戏。

### ClickOutsideClose

`Register` 要求已经 `Add` 的 `GodotUiStack`（`Get<IUiStack>()` 必须是它），否则抛 `InvalidOperationException`。模块是 `internal`，没有 `Get` 键。它订阅 `PagePresented` / `PageDismissed`，在主窗输入里用页面的全局矩形判断，只调用已有的 `IUiStack.CloseTop`。`Init` 时主循环必须是场景树。矩形面积还是 0 时不关闭。

### AsyncAssets

`Register` 要求已经 `Add` 的 `GodotAssetLoader`。取用是 `Get<AsyncAssetLoader>()` 和 `Get<ReleaseQueue>()`。`AsyncAssetsPlugin` 的 `releasesPerFrame` 默认 8，且必须大于 0。

`LoadAsync` 只发出后台请求。完成发生在后续 `Tick`：状态变为已加载的那一帧，先取走后台结果，再对每个未取消的 handle 调一次 `GodotAssetLoader.Load<T>`。同路径请求合并。取消的 handle 不会 `Load`，也不占引用。路径只接受 `res://` 与 `uid://`。`ReleaseQueue` 每帧最多 `Release` 次数等于构造时的 N，`Shutdown` 时同步清空。

### UiLifecycle

`Register` 要求已经 `Add` 的 `GodotUiStack`。取用是 `Get<UiLifecycleModule>()`。页面可选实现 `IUiPageLifecycle`（`OnCovered` / `OnRevealed`）。

打开序只来自 `PagePresented` / `PageDismissed`，不另做一套栈。栈顶按打开顺序，与 `CloseTop` 一致，不按 `UiLayer`。`GodotUiStack.Shutdown` 只调用 `OnClose`，不发 `PageDismissed`，因此这段时间没有 `OnRevealed`。回调里不要 `Open` 或 `CloseTop`。核心侧页面生命周期仍然只有 `IUiPage.OnOpen` / `OnClose`。

### CutoutSkeleton

`Register` 不要求已经 `Add` 的服务。取用是 `Get<CutoutSkeletonModule>()`。`Attach` 用调用方给的骨骼表和槽位表建 Godot 内置 `Skeleton2D` / `Bone2D`。槽位要么是挂在一根骨头上的 `Sprite2D`，要么是骨架上的蒙皮 `Polygon2D`（`CutoutSkinDefinition`，骨头路径相对骨架，权重和顶点对齐）。`SetSlotTexture` 两种都只改贴图。片段在同一台 `AnimationPlayer` 上，不按贴图复制；`CreateRotationClip` 默认用 `Cubic` 插值，`Play` 支持可选 `customBlend`。`SpineSine` 可选：调用方点名哪些骨骼，每帧沿 `BoneNames` 由前向后滞后相位把旋转写成静息角加正弦，并支持 `SpineSineSpeedScale`（动态速率倍率）与 `SpineSineBendBias`（转向弯曲偏置）；`AmplitudeScales` 与名单等长，用来让振幅沿链变化或反向，系数为 0 的骨头不写旋转；`ScaleXAmplitudes` 可选，按 `sin²` 在每个周期对称缩短两次局部 `Scale.X`（从静息收到 `1 - 振幅`），不写根节点，关掉正弦时同步恢复旋转与缩放、重新打开时立即写回姿态。不改骨骼层级，也不改贴图。`Tick` 尊重各骨架根节点的 `IsInsideTree()` 与 `CanProcess()`（暂停时自动跳过 `Pausable` 骨架），并把本帧还在摆动的骨架合并为一次空闲补写，避免每套各排一个 `CallDeferred`。直接调用 `Advance` 的单套骨架仍自己推迟一次。`SetUniformScale` 写根节点缩放的绝对值，保留已经有的 Y 符号。插件里没有物种、基因或玩法表。

### MusicCrossfade

`Register` 要求已经 `Add` 的 `GodotAudio` 和 `GodotAssetLoader`。取用是 `Get<MusicCrossfadeModule>()`。`MusicCrossfadePlugin` 的 `defaultDurationSeconds` 默认 1.0f，必须为非负有限数。

模块在 `GodotAudio.Host` 下创建双轨 `AudioStreamPlayer`（均走 `Music` 总线），统一受 `GodotAudio.SetVolume(AudioBus.Music, ...)` 控制。过渡曲线采用等功率 `sin`/`cos`，中途打断时旧轨从当前增益平滑淡出，不跳变；先加载新曲 `AssetTicket` 成功后再切换旧轨；淡出结束或 `StopImmediate` / `Shutdown` 时释放所有 `AssetTicket`。同时订阅 `GodotAudio.MusicPlayed` / `MusicStopped`：直接切歌或停歌时会立即停止淡化轨道，避免叠音。未挂载插件时，`GodotAudio.PlayMusic` / `StopMusic` 行为不变。

### Scheduler

纯 C# 插件，只引用 `SlimFramework`，禁止引用 `SlimFramework.Godot`。`Register` 不要求其它已 `Add` 的服务。取用是 `Get<SchedulerModule>()`。

提供 `After`、`Every`、`CancelAll` 与幂等句柄 `ScheduledTaskHandle`。`Init` 时可选读取 `FlowMachine`：暂停期间跳过 `ignorePause == false` 的任务，`ignorePause == true` 的任务继续推进。回调内可安全增删或取消任务，不抛枚举修改异常；`Shutdown` 清空全部任务。

### NodePool

`Register` 要求已经 `Add` 的 `GodotAssetLoader`。取用是 `Get<NodePoolModule>()`。单场景默认上限默认 64，必须 >= 0。

按场景路径共享单份 `AssetTicket<PackedScene>`，提供 `Prewarm`、`Rent<T>`、`Return` / `TryReturn`、`Clear` / `ClearAll`、`PruneDeadLoans`。节点可选实现 `IPoolable`（`OnRent` / `OnReturn`）。归还时节点离树保存；离树闲置节点在超上限、`Clear` 或 `Shutdown` 时调用 `Free()` 避免退出泄漏。`Clear` / `ClearAll` 会自动清理已被外部销毁的租出记录；若仍有活跃租出节点，延迟至最后一份归还、清理或 `Shutdown` 再释放场景票据。

### SceneTransition

`Register` 不要求其它已 `Add` 的服务；`Init` 时主循环必须是 `SceneTree`，可选获取 `IUiStack`。取用是 `Get<SceneTransitionModule>()`。

在 `SceneTree.Root` 挂顶层 `CanvasLayer`（`Layer = 1024`，`ProcessMode = Always`）做全屏颜色淡出 → 发起切场 → 等待延迟换场就位 → 淡入，过渡期间防重入并拦截输入。切场前先校验路径协议与 `ResourceLoader.Exists`，不存在直接抛 `FileNotFoundException` 避免卡死黑屏。由于 `ChangeSceneToFile` 为帧末延迟换场，`onAfterSwitch` 与淡入通过同队列 `CallDeferred` 延后至新场景进树后触发。可选在黑屏最深处调用 `IUiStack.CloseAll()` 与 `onBeforeSwitch` / `onAfterSwitch` 回调；若回调或切场抛异常，自动中止过渡并恢复输入拦截。

## 怎么验证

八个插件工程都在 `SlimFramework.sln` 里。`Scheduler` 完整运行时以及 `CrossfadeMixer`、`CutoutSkeleton` 校验、`PoolBucket`、`TransitionStepper` 与注册前提均由 `tests/SlimFramework.Tests` 覆盖：

```bash
dotnet build SlimFramework.sln -c Release
dotnet test tests/SlimFramework.Tests/SlimFramework.Tests.csproj -c Release --no-build
```

`samples/DemoGame` 的 `GameRoot` 在 `base.Configure` 之后 `Use` 了 `ClickOutsideClosePlugin`（以及示例 `DemoPlugin`）。它不 `Use` 其余七个插件。无头 Runner 不引用这些插件，不能证明插件行为。

动了 Godot 插件时，仍按 [CONTRIBUTING.md](../CONTRIBUTING.md) Play `samples/DemoGame` 的 `Main.tscn`（三行 OK，且没有 `ScriptTypeBiMap` 重复登记）。剪影换装和对战看 `samples/CutoutSkeletonDemo`。

## 常见写错

- 把 `app.Use(插件)` 写进 `SlimBootstrap.Configure`。
- 引用 `samples/` 或游戏工程，或让 `src/` 引用 `plugins/`。
- 为了少建一个工程，把功能直接加进核心或适配层的默认启动路径。
- 在 `LoadAsync` 的当帧就调用 `GodotAssetLoader.Load`。完成必须等后续 `Tick`。
- 让 UiLifecycle 按 `UiLayer` 决定栈顶，或在 `GodotUiStack.Shutdown` 期间期待 `OnRevealed`。
- `GodotUiStack` 还没 `Add` 就 `Use` 点外部关闭或 UI 生命周期；`GodotAudio` / `GodotAssetLoader` 还没 `Add` 就 `Use` 对应依赖它们的插件。
- 让 `Scheduler` 引用 `SlimFramework.Godot`，或让 `samples/SlimFramework.Demo` 引用需要 Godot 的插件。
- 对离树闲置节点只调 `QueueFree()` 不调 `Free()`，导致退出时 `ObjectDB` 泄漏。
- 把物种表、换装档位或玩法规则写进 `CutoutSkeleton`。
