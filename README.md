# For agents

SlimFramework is a small Godot 4 C# game framework. The product is the libraries, not a game.

Dependency direction (enforced by `Directory.Build.targets` where noted):

```
samples/DemoGame  →  SlimFramework.Demo  →  SlimFramework  →  SlimFramework.Contracts
                  →  SlimFramework.Godot →  SlimFramework
samples/CutoutSkeletonDemo → SlimFramework.Godot, plugins/CutoutSkeleton
tools/Slim.SaveTool → SlimFramework.Contracts
tools/Slim.AssetCatalogTool → SlimFramework.Contracts, SlimFramework
plugins/*           → SlimFramework (+ optional SlimFramework.Godot)
```

`plugins/ClickOutsideClose` closes the top page when the pointer presses outside that page's rectangle. Games `Use` it after `base.Configure`. `SlimBootstrap.Configure` does not. `samples/SlimFramework.Demo` must not reference it. Hooks are `GodotUiStack.PagePresented` and `PageDismissed`; with no subscriber, open and close stay as they are. Optional plugins are ClickOutsideClose, AsyncAssets, UiLifecycle, CutoutSkeleton, MusicCrossfade, Scheduler, NodePool, and SceneTransition; the map is `docs/architecture.md`「全局能力地图」.

`plugins/CutoutSkeleton` is an opt-in Godot `Skeleton2D` / `Bone2D` cutout rig: a slot is a `Sprite2D` or a skinned `Polygon2D`, slot swap only changes the texture, clips stay on one `AnimationPlayer`, and an optional sine writes only the bones the caller names (with optional per-bone rotation scales and local `Scale.X` foreshortening). Multiple rigs share one deferred sine write per frame and respect `Root.CanProcess()`. `SetUniformScale` keeps the sign of root scale Y. It does not know species or game rules. `samples/CutoutSkeletonDemo` owns the open-ocean fish mapping and the watch-only combat scene. Do not put that mapping or those rules in the plugin, in core, or in `samples/DemoGame`. `SlimBootstrap.Configure` does not `Use` it.

Area checklists: `AGENTS.md`, then the `DOMAIN.md` next to the code (`src/SlimFramework`, `src/SlimFramework.Contracts`, `src/SlimFramework.Godot`, `plugins`, `tools`, `samples`). Those files do not permit growing the core.

Never add a `ProjectReference` from `src/` or `tools/` to `samples/` or to a game. Game code may reference the framework. `SlimFramework` must not reference `GodotSharp`; engine types live in `SlimFramework.Godot` (`namespace SlimFramework.GodotAdapter`).

Public entry: `SlimApp` (`src/SlimFramework/SlimApp.cs`). Modules implement `IModule`. Plugins implement `IPlugin` and are attached with `SlimApp.Use`. Godot games subclass `SlimBootstrap`.

Luban runtime (do not edit casually): `src/SlimFramework/External/Luban`, namespace `Luban`.
Shared protos: `src/SlimFramework.Contracts/Protos`. Game-only protos stay in the game or in `samples/SlimFramework.Demo/Protos`.
Sample table + save round-trip: `samples/SlimFramework.Demo/DemoSession.cs`.

Build: `dotnet build SlimFramework.sln`. Unit tests: `dotnet test tests/SlimFramework.Tests/SlimFramework.Tests.csproj`. Headless proof: `dotnet run --project samples/SlimFramework.Demo.Runner`.

CI (`.github/workflows/ci.yml`) runs `dotnet build SlimFramework.sln -c Release`, `dotnet test tests/SlimFramework.Tests/SlimFramework.Tests.csproj -c Release --no-build`, `dotnet run --project samples/SlimFramework.Demo.Runner`, then `tools/Slim.AssetCatalogTool generate` on `samples/DemoGame/Assets/resource_refs.json` and compares the output to the committed catalog bytes and `AssetKeys.cs`. It then installs `p7zip-full` and runs `tools/Luban/generate.sh` with no arguments, expecting exit code 2. That Luban call checks the archive and prints usage. It does not generate tables. There is no `luban.conf` in this repo.

Luban CLI is pinned at `third_party/Luban` (4.12.0, not Luban 5). Generate with `tools/Luban/generate.sh`. Games do not pick their own CLI. Runtime stays `src/SlimFramework/External/Luban`.

`SlimBootstrap` and `UiPage` are not compiled into `SlimFramework.Godot`. Games import `src/SlimFramework.Godot/build/SlimFramework.Godot.targets`, which copies those scripts into the game project and compiles them there. That is what gives each type one `res://` path. Putting them back in the adapter assembly makes the Godot editor register the same type twice on Play.

License: root `LICENSE` (MIT). Third-party Luban notices stay in `THIRD_PARTY_NOTICES.md`.

`samples/DemoGame` keeps `Sdk="Godot.NET.Sdk/4.7.2"` so the Godot 4.7.2 editor does not rewrite the project. Plain `dotnet build` does not need the editor: `SlimDemoGameEditorBuild` stays off, the SDK's implicit GodotSharp reference is disabled, and the repo `GodotSharp` package is used instead. The editor passes `-p:GodotTargetPlatform=...`, which turns that property on and uses the SDK references. The project file is `SlimFramework.DemoGame.csproj` (Godot looks up `{assembly_name}.csproj`). Details: `samples/DemoGame/README.md`.

`samples/CutoutSkeletonDemo` keeps `Sdk="Godot.NET.Sdk/4.7.2"` as well, with its own `SlimCutoutSkeletonDemoEditorBuild` switch. Play `samples/CutoutSkeletonDemo/project.godot` `Main.tscn` for the slot-swap lab, and `Combat.tscn` for the 30-fish watch-only fight. Headless slot swap: `godot --headless --path samples/CutoutSkeletonDemo` prints `SlimFramework cutout skeleton sample smoke OK` and quits. Headless combat: `godot --headless --path samples/CutoutSkeletonDemo -- --combat` prints `SlimFramework cutout combat sample smoke OK` and quits. Those runs do not replace DemoGame AdapterSmoke.

`samples/EmptyGame` is a copy-out shell for a new game repository (submodule consumer). It is not in `SlimFramework.sln`. Do not build it inside this repo, and do not put gameplay in `samples/DemoGame`. Do not add a `ProjectReference` from `src/`, `plugins/`, or `tools/` to `samples/EmptyGame`.

Merge gates: `CONTRIBUTING.md`, `docs/architecture.md`, `docs/extension-rules.md`, `docs/gap-backlog.md`. Do not push `main`. Framework API, layering, Godot adapter, save format, and Luban pin changes need a PR plus Forge architecture review. Godot-touching changes also need a local AdapterSmoke pass: Play `samples/DemoGame` `Main.tscn` must print `SlimFramework Godot adapter smoke OK`, `SlimFramework asset catalog smoke OK`, and `SlimFramework DemoSession OK`, and must not double-register in `ScriptTypeBiMap`.

# SlimFramework

轻量 Godot 4 / C# 游戏框架。给独立游戏用：模块生命周期、事件、流程、存档信封、偏好、资源目录、Luban 表加载，以及一层薄的 Godot 适配。

不包含关卡、剧情、具体 UI 皮肤。那些放在游戏程序集里，通过 `IPlugin` 接进来。

## 环境

- .NET SDK 8
- 可选：Godot 4.7.2 .NET 编辑器（打开 `samples/DemoGame` 或 `samples/CutoutSkeletonDemo` 时需要）
- `GodotSharp` 4.7.2、`Google.Protobuf` 3.34.1、`Grpc.Tools` 2.80.0（版本写在 `Directory.Build.props`）

## 构建

```bash
dotnet build SlimFramework.sln
dotnet test tests/SlimFramework.Tests/SlimFramework.Tests.csproj
dotnet run --project samples/SlimFramework.Demo.Runner
dotnet run --project tools/Slim.SaveTool -- pack /tmp/slot.sav night-1
dotnet run --project tools/Slim.SaveTool -- unpack /tmp/slot.sav
dotnet run --project tools/Slim.AssetCatalogTool -- generate samples/DemoGame/Assets/resource_refs.json \
  --catalog samples/DemoGame/Assets/resource_refs.bytes \
  --code samples/DemoGame/AssetKeys.cs \
  --namespace SlimFramework.DemoGame \
  --class AssetKeys \
  --project samples/DemoGame
tools/Luban/generate.sh -t client -c cs-bin -d bin --conf Data/luban.conf -x outputCodeDir=Game/Scripts/Config -x outputDataDir=Game/Resource/Config
```

持续集成见 `.github/workflows/ci.yml`：`dotnet build SlimFramework.sln -c Release`，然后 `dotnet run --project samples/SlimFramework.Demo.Runner`，再对 `samples/DemoGame` 的资源清单跑 `Slim.AssetCatalogTool generate` 并与已提交的目录字节、`AssetKeys.cs` 比较，最后安装 `p7zip-full` 并无参数执行 `tools/Luban/generate.sh`（期望退出码 2，只核对压缩包并打印用法，不生成表）。

`dotnet build` 不需要安装 Godot。Runner 会加载一张 Luban bin 表、用 protobuf 做一次存档往返，并走一遍流程 / 偏好 / 资源目录（含 DisplayKey 查找和非法目录拒绝）。

`samples/DemoGame` 同一份 csproj 同时给命令行和 Godot 4.7.2 编辑器用。Sdk 保持 `Godot.NET.Sdk/4.7.2`；无编辑器时引用仓库里的 GodotSharp 包，编辑器构建（传入 `GodotTargetPlatform`）改用 SDK 自带引用。打开方式和开关见 [samples/DemoGame/README.md](samples/DemoGame/README.md)。

## 目录

```
src/SlimFramework.Contracts   共享 protobuf（存档信封、资源 ref）
src/SlimFramework              核心。无 Godot 类型
src/SlimFramework/External/Luban   Luban C# 运行时（命名空间 Luban）
src/SlimFramework.Godot        Godot 适配（程序集名 SlimFramework.Godot）
samples/SlimFramework.Demo     示例游戏逻辑，不引用 Godot
samples/SlimFramework.Demo.Runner
samples/DemoGame               最小 Godot 工程。主场景冒烟 Godot 适配，再跑 DemoSession
samples/CutoutSkeletonDemo     剪影换装和对战样例。Use CutoutSkeleton，鱼的部位对照和对战规则留在这里
samples/EmptyGame              新游戏空壳。拷到单独的仓库再用，不进解决方案，不放玩法
tools/Slim.SaveTool            只依赖契约的存档信封工具
tools/Slim.AssetCatalogTool    资源清单 → ResourceRefCatalog 字节 + DisplayKey 常量类
tools/Luban/generate.sh        用锁定的 Luban CLI 生成表
third_party/Luban              Luban 4.12.0 CLI 压缩包和校验
plugins/                       可选插件（ClickOutsideClose、AsyncAssets、UiLifecycle、CutoutSkeleton、MusicCrossfade、Scheduler、NodePool、SceneTransition）。游戏 Use，不进 SlimBootstrap 默认列表
tests/SlimFramework.Tests      核心、契约、工具与无头插件内核单元测试（dotnet test）
docs/                          分层、扩展规则、缺口、Luban、Protobuf
AGENTS.md                      改哪一块先读哪一块的 DOMAIN.md
CONTRIBUTING.md                贡献方式与合并门禁
.github/workflows/ci.yml       Release 构建和无头 Demo
```

## 接到自己的游戏

完整立项、玩法迁移与框架升级同步步骤见 [docs/new-game-guide.md](docs/new-game-guide.md)；可拷贝空壳与核对清单在 [samples/EmptyGame/README.md](samples/EmptyGame/README.md)。空壳不进 `SlimFramework.sln`。玩法留在那个游戏仓库里，不要写进 `samples/DemoGame`。

### 子模块

框架仓库根不要当成 Godot 工程打开。把本仓库加为子模块，游戏工程只做 ProjectReference：

```bash
git submodule add https://github.com/tofuknight/SlimFramework.git third_party/SlimFramework
```

```xml
<Import Project="third_party/SlimFramework/src/SlimFramework.Godot/build/SlimFramework.Godot.targets" />
<ItemGroup>
  <ProjectReference Include="third_party/SlimFramework/src/SlimFramework.Godot/SlimFramework.Godot.csproj" />
  <Compile Remove="third_party/**" />
</ItemGroup>
```

`Compile Remove` 是必须的：Godot.NET.Sdk 会编译工程目录下全部 `.cs`。子模块如果躺在游戏目录里，不排除就会和引用的程序集撞类型。子模块放在游戏目录外面时可以不写这条。

`Import` 也是必须的。`SlimBootstrap` 和 `UiPage` 不编进适配程序集，而是在构建时拷到游戏工程的 `SlimFramework.Scripts/` 再编译。这样每个类型只有一条 `res://` 脚本路径。少了这次拷贝，编辑器 Play 会把同一个类登记两次。

核心程序集 `SlimFramework.csproj` 只有在你不需要 Godot 适配时才单独引用（无头工具、编辑器外测试）。

### 入口

游戏根节点继承 `SlimBootstrap`，在 `Configure` 里 `Use` 自己的插件：

```csharp
public partial class GameRoot : SlimBootstrap
{
    protected override void Configure(SlimApp app)
    {
        base.Configure(app);
        app.Use(new MyGamePlugin());
    }
}
```

`base.Configure` 会挂上：`GodotAssetLoader`、`SaveService`、`PreferenceStore`、`FlowMachine`、`GodotAudio`、`GodotUiStack`。

`project.godot`：

```
[autoload]
Bootstrap="*res://Game/GameRoot.cs"
```

或者像 `samples/DemoGame` 那样把该节点设成主场景。节点脚本通过 `SlimApp.Current` 取服务。

### 插件怎么接

实现 `IPlugin`。`Register` 里只能调用框架服务，例如 `app.Get<SaveService>().Register(...)`、`app.Get<FlowMachine>().Register(...)`。玩法类型留在游戏程序集。

## Luban 与 Protobuf

生成步骤、表放哪、存档段怎么写，见 [docs/LUBAN.md](docs/LUBAN.md) 和 [docs/PROTOBUF.md](docs/PROTOBUF.md)。

约定：

- Luban 运行时在框架里；**CLI 锁在 `third_party/Luban`（4.12.0）**；**表类和 `.bytes` 在游戏里**。示例表在 `samples/SlimFramework.Demo/Config`，生成脚本是 `tools/Luban/generate.sh`。
- 框架认识的 protobuf 只有 `SaveSlot` 和 `ResourceRefCatalog`。
- 玩法 message（示例 `DemoProfile`）编译进游戏工程，作为 `ISaveContributor` 的一段字节放进信封。

## 和 back-night 的差别

保留了模块、帧更新、事件、流程、存档参与者、资源引用、UI 层、Node 单例这些用途，但组合根改成显式的 `SlimApp`，不再用反射单例当服务定位器。Godot API 只出现在 `SlimFramework.Godot`。核心可以在没有编辑器的进程里跑（Demo Runner 就是这样）。

可选插件不进 `SlimBootstrap` 默认列表，清单见 [docs/architecture.md](docs/architecture.md)「全局能力地图」。扩展边界见 [docs/extension-rules.md](docs/extension-rules.md)。

分层、双 SDK、Luban / Protobuf 放哪、类型落点，以及全局能力地图：[docs/architecture.md](docs/architecture.md)。新游戏立项与框架同步指南：[docs/new-game-guide.md](docs/new-game-guide.md)。贡献和合并门禁：[CONTRIBUTING.md](CONTRIBUTING.md)。缺口：[docs/gap-backlog.md](docs/gap-backlog.md)。各目录写作约束：[AGENTS.md](AGENTS.md)。
