# PromeSim 外部 ACR 插件接入、模拟与优化完整指南

本文档面向需要在 **不修改 `PromeSim` 公开仓库、不将私有 ACR 代码合入公开仓库** 的前提下，将外部 ACR 接入 `PromeSim` 进行离线仿真、扣分诊断、参数扫描与循环优化的开发者。

---

## 1. 整体架构：为什么能做到零入侵隔离

`PromeSim` 将「仿真引擎与公开职业规则」和「具体 ACR 决策代码」彻底解耦为两层：

```text
[公开仓库 PromeSim]
├── src/PromeSim.Core          # DES 离散事件引擎、伤害数学、寻优器、IAcrAdapterPlugin 契约与加载器
├── src/PromeSim.Jobs          # 全部 21 个 FFXIV 7.x 战斗职业状态机 (IJobModule) 与 JobRegistry
├── src/PromeSim.HostShim      # AsyncLocal<SimHostContext> 并发隔离伪宿主 (PromeRotation / Dalamud API 与全职业量谱替身)
├── src/PromeSim.Adapters.Sample # 内置公开示例插件 (AdapterId = "sample", 支持全 21 职业)
├── src/PromeSim.Cli / Web / Mcp # 统一通过 AcrPluginRegistry 调用插件
└── plugins/                   # (.gitignore 忽略) 放置外部私有 ACR 插件 DLL

[独立私有目录 ../MyAcr.PromeSimAdapter]   (与 PromeSim 完全分离，独立私有仓库)
├── src/MyAcr.Adapter/         # 只读 <Compile Include="...\MyAcr\*.cs" Link="..." /> + IAcrAdapterPlugin 实现
└── tests/MyAcr.Adapter.Tests/ # 真实 ACR 端到端回归测试与动态加载测试
```

核心隔离机制：
- **只读源码链接**：私有适配器项目通过 MSBuild `<Compile Include="..." Link="..." />` 直接编译原 ACR 的 Resolver / Opener 源码，原 ACR 仓库零修改。
- **运行期插件动态加载**：`AcrPluginRegistry` 使用自定义 `AssemblyLoadContext` 加载外部 DLL，并强制与主进程共享 `PromeSim.Core`、`PromeSim.HostShim`、`PromeSim.Jobs`、`PromeSim.Data` 四个程序集，保证接口类型一致且 `SimHostScope.Current` 的 `AsyncLocal` 在多核 `Parallel.ForEach` 下不串态。
- **优先级自动切换**：调用 `AcrPluginRegistry.Resolve(jobKey, preferredAdapterId)` 时，未指定 `adapterId` 会**优先选用已加载的外部插件**；当 `plugins/` 为空时自动回退内置 `sample` 插件，确保公开仓库开箱即用。

---

## 2. 如何开发并导入外部 ACR 插件

### 2.1 创建独立私有适配器项目

在 `PromeSim` 同级目录（或你自己的私有 ACR 仓库的 `tools/` 子目录）新建类库项目，关键 `.csproj` 配置如下：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <EnableDynamicLoading>true</EnableDynamicLoading>
    <PromeSimRepoDir Condition="'$(PromeSimRepoDir)' == ''">$([System.IO.Path]::GetFullPath('$(MSBuildThisFileDirectory)..\..\PromeSim'))</PromeSimRepoDir>
    <MyAcrRepoDir Condition="'$(MyAcrRepoDir)' == ''">$([System.IO.Path]::GetFullPath('$(MSBuildThisFileDirectory)..\..\MyAcrRepo'))</MyAcrRepoDir>
    <PromeSimPluginsDir Condition="'$(PromeSimPluginsDir)' == ''">$(PromeSimRepoDir)\plugins\my-acr</PromeSimPluginsDir>
  </PropertyGroup>

  <!-- 必须设置 Private=false + ExcludeAssets=runtime，确保与主进程共享 IAcrAdapterPlugin 与 SimHostScope -->
  <ItemGroup>
    <ProjectReference Include="$(PromeSimRepoDir)\src\PromeSim.Core\PromeSim.Core.csproj">
      <Private>false</Private>
      <ExcludeAssets>runtime</ExcludeAssets>
    </ProjectReference>
    <ProjectReference Include="$(PromeSimRepoDir)\src\PromeSim.HostShim\PromeSim.HostShim.csproj">
      <Private>false</Private>
      <ExcludeAssets>runtime</ExcludeAssets>
    </ProjectReference>
  </ItemGroup>

  <!-- 只读链接你自己的 ACR 决策源码（跳过 UI / 绘图 / 非战斗模块） -->
  <ItemGroup>
    <Compile Include="$(MyAcrRepoDir)\src\Jobs\WAR\Data\*.cs" Link="Linked\WAR\Data\%(Filename)%(Extension)" />
    <Compile Include="$(MyAcrRepoDir)\src\Jobs\WAR\Action\**\*.cs" Link="Linked\WAR\Action\%(RecursiveDir)%(Filename)%(Extension)" />
    <Compile Include="$(MyAcrRepoDir)\src\Jobs\WAR\Opener\*.cs" Link="Linked\WAR\Opener\%(Filename)%(Extension)" />
  </ItemGroup>

  <!-- 构建后自动同步 DLL 到 PromeSim/plugins/my-acr/ -->
  <Target Name="DeployToPromeSimPlugins" AfterTargets="Build" Condition="Exists('$(PromeSimRepoDir)')">
    <MakeDir Directories="$(PromeSimPluginsDir)" />
    <Copy SourceFiles="$(TargetPath)" DestinationFolder="$(PromeSimPluginsDir)" SkipUnchangedFiles="true" />
    <Copy SourceFiles="$(TargetDir)$(TargetName).pdb" DestinationFolder="$(PromeSimPluginsDir)" SkipUnchangedFiles="true" Condition="Exists('$(TargetDir)$(TargetName).pdb')" />
  </Target>
</Project>
```

> 若你的外部 ACR 依赖自定义 `Settings` / `TargetHelper` 等辅助类，在适配器项目中补一份轻量替身类即可（将目标距离、周围敌人数等转发给 `SimHostScope.Current?.World`）。
> 若你的外部 ACR 基于非 PromeRotation 框架（如其他 Dalamud 战斗框架），可在适配器内部为该框架补充同签名最小替身，将状态查询映射到 `SimHostScope.RequireCurrent().World`。

### 2.2 实现 `IRotationDriver`

`SimulationEngine` 通过 `IRotationDriver` 驱动每一步决策：

```csharp
public sealed class MyWarRotationDriver : IRotationDriver
{
    private readonly IJobModule _jobModule;
    private readonly AcrDriverOptions _options;

    public string Name => string.IsNullOrWhiteSpace(_options.Label) ? "MyACR-WAR" : _options.Label!;

    public MyWarRotationDriver(IJobModule jobModule, AcrDriverOptions options)
    {
        _jobModule = jobModule;
        _options = options;
    }

    public void Initialize(SimWorld world)
    {
        // 初始化该 ACR 所需的 QT 开关、起手对象与默认参数
    }

    public IReadOnlyList<ScheduledPrePullAction> GetPrePullActions(SimWorld world)
    {
        using var _ = SimHostScope.Enter(world, _jobModule);
        // 返回负时间戳的倒计时预备动作，例如 -1500ms 爆发药、-300ms 突进
        return Array.Empty<ScheduledPrePullAction>();
    }

    public void OnCombatStart(SimWorld world)
    {
        using var _ = SimHostScope.Enter(world, _jobModule);
        // 装载开怪后的起手序列
    }

    public DriverActionRequest? DecideNextAction(SimWorld world, bool isGcdReady, bool canWeaveOffGcd)
    {
        using var _ = SimHostScope.Enter(world, _jobModule);
        // 1. 若起手队列未执行完，按顺序消费起手动作
        // 2. 否则按原 ACR 真实优先级遍历 GCD / OffGCD Resolver，命中后返回 DriverActionRequest
        return null;
    }
}
```

**并发安全要点**：
- 每次进入外部 ACR 代码前必须用 `using var _ = SimHostScope.Enter(world, _jobModule);` 包裹。
- 避免将可变战斗状态写入 `static` 字段；若原 ACR 存在共享配置对象，应在 `Driver` 构造或 `Initialize` 时独立实例化。

### 2.3 导出 `IAcrAdapterPlugin`

在适配器项目中添加一个拥有**公共无参构造函数**的 `IAcrAdapterPlugin` 实现类（完整写法可参考公开示例 [SampleAcrAdapterPlugin.cs](../src/PromeSim.Adapters.Sample/SampleAcrAdapterPlugin.cs)）：

```csharp
public sealed class MyAcrAdapterPlugin : IAcrAdapterPlugin
{
    public string AdapterId => "my-acr";
    public string DisplayName => "My Custom ACR";
    public string Version => "1.0.0";
    public IReadOnlyList<string> SupportedJobs { get; } = ["WAR", "PLD", "DRK"];

    public string GetDefaultOpener(string jobKey) => "lv100";

    public IRotationDriver CreateDriver(string jobKey, IJobModule jobModule, AcrDriverOptions options)
        => new MyWarRotationDriver(jobModule, options);

    public IReadOnlyList<AcrSweepPreset> BuildSweepPresets(string jobKey, bool enablePotion)
    {
        // 可选：定义 sweep 参数矩阵扫描要对比的起手/策略组合
        return
        [
            new("Lv100 | 留1突进", "lv100", new AcrDriverOptions { Opener = "lv100", EnablePotion = enablePotion, ReserveGapCloser = true, ReservedGapCloserCharges = 1 }, ReserveGapCloser: true, ReservedGapCloserCharges: 1),
            new("Lv100 | 不留突进", "lv100", new AcrDriverOptions { Opener = "lv100", EnablePotion = enablePotion, ReserveGapCloser = false, ReservedGapCloserCharges = 0 }, ReserveGapCloser: false, ReservedGapCloserCharges: 0),
        ];
    }

    public AcrSourceRepoInfo InspectSourceRepo()
    {
        // 可选：返回你私有 ACR 仓库的当前 git commit 和脏文件列表，供实验账本追溯
        return new("unknown", Array.Empty<string>());
    }
}
```

### 2.4 加载与验证插件

支持三种加载方式（按优先级叠加发现）：
1. **默认目录**：将插件 DLL 放入 `PromeSim/plugins/<插件名>/`（该目录已在 `.gitignore` 忽略）。
2. **环境变量**：设置 `PROMESIM_PLUGINS_DIR`（支持分号分隔多个路径）。
3. **命令行参数**：执行 CLI 时传入 `--plugin <dll或目录路径>`。

运行以下命令确认插件已被识别：

```powershell
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- plugins
```

预期输出中会出现 `[External] my-acr` 以及对应 DLL 路径。需要显式切换内置示例与外部插件时，在任意命令加上 `--adapter sample` 或 `--adapter my-acr`。

### 2.5 无源码直接加载第三方 PR 二进制 DLL（`PromeSim.Adapters.PromeBinary`）

如果你只有已编译的 `PromeRotation` 框架 `.dll`（没有源码），`PromeSim` 内置了基于 `Mono.Cecil` 的内存程序集重绑定加载器（`PromeBinaryRewriter`），会在内存中完成三项透明重写（原 DLL **零修改、零文件锁**）：
- 将对 `PromeRotation` / `Dalamud` / `FFXIVClientStructs` / `ECommons` / `Lumina` / `ImGui` 的程序集引用统一重绑定至 `PromeSim.HostShim`；
- 重定向 `Type.GetType("..., PromeRotation")` 等动态反射查找字符串至 `PromeSim.HostShim`（兼容通过反射读取治疗量谱的 ACR）；
- 将 `Environment.TickCount64 / TickCount` 实时墙钟调用重定向至与 DES 仿真时间同步的 `SimClock`，防止离线高速仿真下内部防抖/窗口计时器停滞。

两种接入方式：
1. **目录自动发现（推荐，支持 Web 热重载）**：将第三方 PR ACR 的 `.dll` 放入 `PromeSim/plugins/pr-binary/`（已加入 `.gitignore`），或设置环境变量 `PROMESIM_PR_BINARY_DIR`（支持分号分隔多路径）。CLI / Web / MCP 启动时均会自动发现其中的全部 `[RotationMetadataAttribute]` + `IRotation` 职业入口。
2. **命令行临时指定**：
   ```powershell
   # 查看该二进制 DLL 发现的全部职业与自动分配的 adapterId（格式 prbin-<文件名>）
   dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- plugins --pr-dll "path\to\ThirdParty.ACR.dll"

   # 对任意已支持的 21 战斗职业运行仿真、套件或扣分诊断
   dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- run --pr-dll "path\to\ThirdParty.ACR.dll" --adapter prbin-thirdparty-acr --job RDM --encounter raid --duration 600
   dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- diagnose --pr-dll "path\to\ThirdParty.ACR.dll" --adapter prbin-thirdparty-acr --job MCH --scenario raid_3gcd_600
   ```
3. **职业支持范围**：`PromeSim.Jobs` 已内置全部 **21 个 FFXIV 7.x 战斗职业**的规则表、默认套件与状态机，二进制 DLL 中包含的任意职业均可直接解锁仿真。

---

## 3. 如何进行离线模拟

### 3.1 准备客户端数据快照（推荐）

`PromeSim` 自带 `data/jobs/*.json` 声明式数值表，无需启动游戏即可直接仿真。若需要核验最新游戏版本数据或检测大版本技改差异，可离线提取本地 `sqpack`：

```powershell
# 提取客户端快照到 data/snapshots/latest.json（已加入 .gitignore）
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- extract "<YourFFXIVPath>\sqpack"

# 跨版本技改 Diff
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- diff data\snapshots\old.json data\snapshots\latest.json
```

### 3.2 CLI 单场景模拟与时间轴导出

```powershell
# 运行 2m 团辅本（默认 3GCD 7.5s 起每 120s 对齐）并导出交互式 HTML 时间轴
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- run --job WAR --encounter raid --sks 420 --duration 600 --html reports\war_raid.html

# 切换副本预设：dummy（纯木桩）| raid2gcd（5.0s 开团辅）| raid（7.5s 开团辅）| downtime（含上天停手）
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- run --job PLD --encounter downtime --sks 420 --duration 390
```

### 3.3 Web 交互式工作台

```powershell
dotnet run --project src\PromeSim.Web\PromeSim.Web.csproj
```

启动后访问 `http://127.0.0.1:5188`（可用 `PROMESIM_URL` 环境变量覆盖监听地址）：
- **适配器切换与无锁热重载**：顶栏下拉框（`#adapterSelect`）可在内置 `sample`、`plugins/` 下的源码适配器插件以及 `plugins/pr-binary/` 下的第三方二进制 PR-ACR 之间实时切换；重新编译或替换 DLL 后，无需重启 Web 进程，直接点击 **「⟳ 热重载」**（`POST /api/adapters/reload`），后端通过可卸载 `AssemblyLoadContext(isCollectible: true)` + `MemoryStream` 内存读入完成无锁重载（不会出现 Windows 文件占用报错）。
- 可视化调整配装副属性、团辅时间轴、上天停手区间与 ACR 策略；
- 支持手工拖拽排轴、**跨插件 / 跨版本 A/B 双时间轴逐 GCD 对比**，以及在线审阅实验账本。

### 3.4 实机属性读取与 FFLogs 状态机校验

- **拉取当前游戏内人物面板**（需本地运行卫月 MCP `http://127.0.0.1:18777/mcp`）：
  ```powershell
  dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- live-stats
  # 或在跑套件时直接带 --live
  dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- suite --job WAR --live
  ```
- **用真实战斗日志校准模拟器状态机**：
  ```powershell
  dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- replay --file path\to\fight.json --job WAR
  ```

---

## 4. 如何进行系统化优化

`PromeSim` 提供「诊断 → 扫参 → 理论天花板对比 → 多场景硬门禁审批」四步优化链路，全部支持 `--json` 输出和 `PromeSim.Mcp` 工具调用。

### 4.1 确定性扣分诊断（`diagnose`）

将数分钟时间轴压缩为高信噪比缺陷清单（未连击裸打、爆发窗口不完整、常驻增伤断档、高威技能在团辅边缘 ±2.5s 错失、卡 GCD、量谱溢出），并给出预估损失威力与时间戳：

```powershell
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- diagnose --job WAR --scenario raid_3gcd_600 --json
```

### 4.2 多核并行参数矩阵扫描（`sweep`）

基于 `SimHostScope` 的 `AsyncLocal` 隔离并行遍历「技速档位 × 插件提供的 `BuildSweepPresets` 策略组合」，按 `EP/s` 降序排名：

```powershell
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- sweep --job WAR --encounter raid --duration 600
```

### 4.3 Beam Search 理论上限寻优（`optimize`）

在 `IJobModule.GetCandidateActions` 定义的合法动作空间（含能力技窗口主动等待以延后进团辅的分支）中进行束搜索，找出理论最高期望威力序列并与真实 ACR 同条件对比：

```powershell
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- optimize --job WAR --encounter raid --duration 180 --sks 420 --beam 48
```

### 4.4 多场景基准套件与防过拟合硬门禁（`suite` + `exp`）

单看木桩极易导致循环针对木桩过拟合而在团辅本掉输出。默认套件 `data/suites/<job>_default.json` 同时评测三个 10 分钟场景：
- `dummy_600`：10 分钟纯木桩
- `raid_2gcd_600`：5.0s 起每 120s 对齐 20s 团辅
- `raid_3gcd_600`：7.5s 起每 120s 对齐 20s 团辅

默认硬门禁策略（`SuiteGatePolicy`）：
- 加权综合 `EP/s` 相对基线 `>= 0.0%`；
- **任意单场景退化不得超过 `-0.30%`**；
- 卡 GCD 增幅 `<= 100ms`；
- 量谱溢出不得增加。

标准迭代闭环：

```powershell
# 1. 建立初始基线实验
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- suite --job WAR --save-exp "baseline-v1" --note "初始基线"

# 2. 诊断问题 + 修改你的私有 ACR 代码 + 重新编译私有适配器插件（自动更新 plugins/ 下的 DLL）
dotnet build ..\MyAcr.PromeSimAdapter\MyAcr.PromeSimAdapter.slnx

# 3. 跑多场景硬门禁并落盘候选实验（通过返回退出码 0，门禁失败返回 2）
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- suite --job WAR --save-exp "opt-raid-align" --note "优化爆发进团辅窗口"

# 4. 在 Web (http://127.0.0.1:5188) 对比双轴并审批，或用 CLI 晋升/驳回
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- exp list
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- exp promote <expId> "实测机制友好，晋升基线"
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- exp reject <expId> "不能把最后一层突进交空"
```

若使用 AI 助手（Antigravity / Claude Code / Codex）协同优化，可将 `src/PromeSim.Mcp` 挂入 MCP 配置，完整工作流见 [AGENT_WORKFLOW.md](../AGENT_WORKFLOW.md)。

---

## 5. 扩展新版本职业 / 适配大版本技改

`PromeSim` 已内置全部 21 个 FFXIV 7.x 战斗职业。当未来版本推出全新职业或大版本技改时：
1. 运行 `extract` 获取新客户端技能/状态 ID 与数值，用 `diff` 定位变更技能，更新或新增 `data/jobs/<job>.json` 与 `data/suites/<job>_default.json`。
2. 在 `src/PromeSim.Jobs/` 更新或新增对应的 `IJobModule`（处理量谱、连击、技能变形、减 CD、必暴直条件与候选动作），并在 [JobRegistry.cs](../src/PromeSim.Jobs/JobRegistry.cs) 注册。
3. 如使用自研源码插件，在私有插件项目中实现对应职业的 `IRotationDriver` 并加入 `IAcrAdapterPlugin.SupportedJobs`；如使用二进制 PR-ACR，将新 DLL 放入 `plugins/pr-binary/` 后在 Web 点击热重载即可。

---

## 6. 常见问题排查

- **插件放入 `plugins/` 后未显示**：确认插件类为 `public`、实现 `IAcrAdapterPlugin`、有公共无参构造函数，且 `.csproj` 中对 `PromeSim.Core` / `PromeSim.HostShim` 设置了 `<Private>false</Private>` 与 `<ExcludeAssets>runtime</ExcludeAssets>`；执行 `plugins --json` 查看 `warnings` 字段。
- **插件内读取 `SimHostScope.Current` 始终为 `null`**：通常是插件输出目录里误复制了第二份 `PromeSim.HostShim.dll`，导致主进程与插件加载了两份不同的 `AsyncLocal` 静态槽。删除插件目录下多余的 `PromeSim.*.dll` 并补齐 `Private=false` 即可。
- **并行扫描（`sweep`）结果每次不一致**：检查外部 ACR 中是否使用了非线程安全的 `static` 缓存字段，将其改为实例字段或存入 `SimWorld`。
- **二进制 PR-ACR 加载后某职业覆盖率异常偏低**：先用 `plugins --pr-dll <dll> --json` 确认加载无 `MissingMethodException` / `MissingFieldException` 警告；若第三方 ACR 调用了尚未在 `PromeSim.HostShim` 中声明的扩展 API 或依赖特定自定义 QT 开关，可在 `PromeSim.HostShim` 补充对应最小签名或通过 CLI/Web 覆盖对应 QT 状态。
