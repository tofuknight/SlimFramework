# 新游戏立项、玩法迁移与框架同步指南

本文说明如何从 Demo 验证过渡到独立游戏仓库，以及在游戏开发期间如何安全、低摩擦地同步 SlimFramework 的后续更新。

空壳本身和拷走清单见 [../samples/EmptyGame/README.md](../samples/EmptyGame/README.md)；框架默认能力与可选插件清单见 [architecture.md](architecture.md)「全局能力地图」；插件边界与脚本暂存细则见 [extension-rules.md](extension-rules.md)。

---

## 核心原则

- **不拷贝框架源码**：新游戏建立独立 Git 仓库，以 **Git Submodule** 挂载 `SlimFramework` 到 `third_party/SlimFramework`。
- **只迁移玩法资产**：关卡、战斗、UI 皮肤、玩法 `.proto`、Luban 表配置与 `.bytes`、资源清单 `resource_refs.json` 全部放在游戏仓库；框架仓库只承载通用库与可选插件。
- **版本显式受控**：子模块固定指向框架的某一个 Commit / Tag，升级和回滚都在游戏仓库内显式可控。

---

## 一、新建游戏项目并迁入玩法

### 1. 用 `EmptyGame` 起独立仓库

不要在 `SlimFramework` 仓库内继续写玩法。新建空的游戏仓库（例如 `MyGame`），将本仓库的 `samples/EmptyGame/` 下的全部文件拷贝到新游戏仓库根目录：

- `project.godot`
- `Game.csproj`、`Game.sln`
- `Game/GameRoot.cs`、`Game/Main.tscn`
- `.gitignore`

**如需修改默认工程名**（把 `Game` 改为 `MyGame`），需同步修改四处：

1. 重命名 `Game.csproj` → `MyGame.csproj`，并修改其 `<RootNamespace>` 与 `<AssemblyName>` 为 `MyGame`。
2. 重命名 `Game.sln` → `MyGame.sln`，并更新解决方案内引用的 `.csproj` 路径与名称。
3. 修改 `project.godot` 中的 `dotnet/project/assembly_name="MyGame"`（Godot 编辑器按此项查找 `{assembly_name}.csproj`）。
4. 同步调整 `Game/GameRoot.cs` 的命名空间（可选，建议与 `<RootNamespace>` 保持一致）。

### 2. 添加 SlimFramework 子模块

在新游戏仓库根目录执行：

```bash
git submodule add https://github.com/tofuknight/SlimFramework.git third_party/SlimFramework
```

检查游戏 `.csproj`（`EmptyGame` 已预置以下三项，不要误删）：

```xml
<Project Sdk="Godot.NET.Sdk/4.7.2">
  ...
  <Import Project="third_party/SlimFramework/src/SlimFramework.Godot/build/SlimFramework.Godot.targets" />
  <ItemGroup>
    <ProjectReference Include="third_party/SlimFramework/src/SlimFramework.Godot/SlimFramework.Godot.csproj" />
    <Compile Remove="third_party/**" />
  </ItemGroup>
</Project>
```

三项各自的作用：

| 配置项 | 作用 | 缺少时的后果 |
| --- | --- | --- |
| `<Import ...SlimFramework.Godot.targets />` | 在 `BeforeCompile` 将 `SlimBootstrap.cs` / `UiPage.cs` 拷贝到游戏工程的 `SlimFramework.Scripts/` 编译 | 缺少基类类型，或编回适配 DLL 引发编辑器 `ScriptTypeBiMap` 重复登记 |
| `<ProjectReference ...SlimFramework.Godot.csproj />` | 引入 Godot 适配层（自动传递引入 `SlimFramework` 与 `SlimFramework.Contracts`） | 无法访问框架服务 |
| `<Compile Remove="third_party/**" />` | 阻止 `Godot.NET.Sdk` 把子模块目录内的 `.cs` 当作游戏源码重复编译 | 与引用的框架程序集发生类型重定义冲突 |

同时确认 `.gitignore` 忽略 `SlimFramework.Scripts/`（该目录为构建暂存副本，不入库）。

### 3. 按需接入官方可选插件

默认能力由 `SlimBootstrap.Configure` 自动挂载（详见 [architecture.md](architecture.md)「全局能力地图」）。若需要 `plugins/` 下的可选插件（如 `ClickOutsideClose`、`AsyncAssets`、`UiLifecycle`、`CutoutSkeleton`、`MusicCrossfade`）：

1. 在游戏 `.csproj` 中追加对应插件的 `ProjectReference`：

```xml
<ProjectReference Include="third_party/SlimFramework/plugins/MusicCrossfade/MusicCrossfade.csproj" />
```

2. 在 `Game/GameRoot.cs` 的 `Configure` 中、**`base.Configure(app)` 之后** `Use`：

```csharp
protected override void Configure(SlimApp app)
{
    base.Configure(app);
    app.Use(new MusicCrossfadePlugin());
    app.Use(new MyGameplayPlugin());
}
```

### 4. 从 Demo 迁入你的玩法资产

将在 Demo 中验证通过的内容整理迁入游戏仓库（**不要引用**框架仓库里的 `samples/SlimFramework.Demo` 或 `samples/DemoGame`）：

- **玩法代码**：业务 `IPlugin`、`IFlowState`、`ISaveContributor`、`ISaveMigrator`、具体 `UiPage` 子类与玩法模块。
- **玩法 Protobuf**：游戏自己的 `.proto` 放在游戏仓库，由游戏 `.csproj` 引用 `Google.Protobuf` 和 `Grpc.Tools`（`GrpcServices="None"`）生成，作为 `ISaveContributor` 的字节段写入 `SaveSlot.sections`。详见 [PROTOBUF.md](PROTOBUF.md)。
- **配表与资源清单**：游戏自己的 `luban.conf`、表数据、生成的表类与 `.bytes`，以及 `resource_refs.json`、生成的 `resource_refs.bytes` 与 `AssetKeys.cs` 均留在游戏仓库。详见 [LUBAN.md](LUBAN.md)。
- **场景与资源**：`.tscn`、贴图、音频等。

### 5. 调用框架内置离线工具

无需把工具拷出子模块，直接在游戏仓库根目录调用即可：

```bash
# 使用框架锁定的 Luban 4.12.0 导表
third_party/SlimFramework/tools/Luban/generate.sh -t client -c cs-bin -d bin \
  --conf Data/luban.conf \
  -x outputCodeDir=Game/Scripts/Config \
  -x outputDataDir=Game/Resource/Config

# 生成资源目录二进制与强类型常量类，并离线校验 Godot 工程路径与 UID
dotnet run --project third_party/SlimFramework/tools/Slim.AssetCatalogTool -- generate Assets/resource_refs.json \
  --catalog Assets/resource_refs.bytes \
  --code Game/AssetKeys.cs \
  --namespace MyGame \
  --class AssetKeys \
  --project .

# 离线检查存档槽位信封
dotnet run --project third_party/SlimFramework/tools/Slim.SaveTool -- unpack /path/to/slot_000.sav
```

### 6. 用编辑器打开并验证

- 用 **Godot 4.7.2 .NET** 打开新游戏仓库根的 `project.godot`（不要打开框架仓库根）。
- `EmptyGame` 的默认入口是主场景 `res://Game/Main.tscn` 上的 `GameRoot` 节点；不要同时在 `project.godot` 里再挂一份同名 Autoload，否则 `GameRoot` 会进入场景树两次。
- 若使用 `godot` CLI，也可在无头环境执行构建与冒烟。

---

## 二、开发期间同步框架更新

根据当前开发节奏，有两种工作流可以自由切换：

### 模式 A：常规稳定升级（推荐日常使用）

适用于框架已合并新功能/修复，游戏仓库按需主动拉取：

```bash
# 1. 拉取框架主干最新提交（或进入子模块切到指定 tag / commit）
git submodule update --remote third_party/SlimFramework
# 指定版本示例：
# git -C third_party/SlimFramework fetch --tags
# git -C third_party/SlimFramework checkout v0.2.0

# 2. 在游戏仓库重新构建并运行验证
#    SlimFramework.Godot.targets 会在编译前自动把新版 SlimBootstrap / UiPage 覆盖到 SlimFramework.Scripts/

# 3. 验证通过后，在游戏仓库提交新的子模块指针
git add third_party/SlimFramework
git commit -m "chore: upgrade SlimFramework"
```

如果升级后发现兼容性问题，在游戏仓库回退 `third_party/SlimFramework` 的提交指针即可立即回滚：

```bash
git checkout HEAD -- third_party/SlimFramework
git submodule update --init --recursive
```

### 模式 B：本地双仓高频联调（框架与游戏同时修改时）

适用于游戏开发初期频繁需要给框架补钩子或新插件、并立刻在游戏里运行验证的场景。`third_party/SlimFramework` 本身就是一个完整的 Git 仓库：

```bash
# 1. 让子模块脱离游离 HEAD，切到分支开发（如 main 或新建 feature 分支）
git -C third_party/SlimFramework checkout -b feat/my-hook

# 2. 直接修改 third_party/SlimFramework 里的框架或插件代码
#    在游戏工程中直接编译、运行 F5 实时联调（无需先推送）

# 3. 调通后，先在子模块内跑完框架验证并提交推送
#    dotnet build SlimFramework.sln -c Release
#    dotnet test tests/SlimFramework.Tests/SlimFramework.Tests.csproj -c Release --no-build
#    dotnet run --project samples/SlimFramework.Demo.Runner
git -C third_party/SlimFramework add -A
git -C third_party/SlimFramework commit -m "feat: ..."
git -C third_party/SlimFramework push -u origin feat/my-hook

# 4. 待框架 PR 合入并切回主干提交后，回到游戏仓库提交更新后的子模块指针
git add third_party/SlimFramework
git commit -m "chore: bump SlimFramework"
```

### 协作者或新机器拉取游戏仓库

首次克隆带子模块的游戏仓库时使用 `--recursive`：

```bash
git clone --recursive <游戏仓库地址>
```

若已普通克隆，补跑一次初始化即可：

```bash
git submodule update --init --recursive
```

---

## 三、长期双仓并行的避坑清单

1. **绝不手改 `SlimFramework.Scripts/` 下的文件**：其中的 `SlimBootstrap.cs`、`UiPage.cs` 每次编译都会被 `SlimFramework.Godot.targets` 覆盖，任何修改必须回到 `third_party/SlimFramework/src/SlimFramework.Godot/`。
2. **绝不让通用能力与玩法混装**：通用引擎/基础设施能力沉淀到框架的 `plugins/`；具体玩法规则、数值表、玩法 Protobuf 留在游戏仓库。
3. **跨引擎或 Luban 版本升级时同步对齐**：
   - 框架升级 Godot 版本时，游戏 `.csproj` 的 `Sdk="Godot.NET.Sdk/<版本>"` 需同步修改。
   - 框架升级 Luban pin 时，在游戏仓库重跑一次 `third_party/SlimFramework/tools/Luban/generate.sh` 重新生成表代码与 `.bytes`。
4. **存档向后兼容**：线上或长期测试存档演进时，遵循 `SaveSlot.format_version` 与 `ISaveMigrator` 链式升级约定，不要修改已有 proto field number。
5. **不直接继承 `NodeSingleton<T>`**：它目前仍编译在 `SlimFramework.Godot.dll` 中、尚未做脚本暂存；在按 [extension-rules.md](extension-rules.md) 完成暂存前，不要让场景脚本继承它。
