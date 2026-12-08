# PromeSim — FFXIV 离线循环威力模拟器与模块化 ACR 寻优框架

`PromeSim` 是一个独立的 `.NET 10` FFXIV 离线战斗仿真与循环寻优框架。它通过**运行期插件机制（`IAcrAdapterPlugin`） + `AsyncLocal` 并发隔离伪宿主（`PromeSim.HostShim`）**，在不耦合私有 ACR 代码的前提下直接驱动外部 ACR 决策逻辑，结合离线客户端 `sqpack` 解包与声明式职业规则表，实现：

1. **模块化外部 ACR 离线仿真**：任何外部/私有 ACR 只需独立实现 `IAcrAdapterPlugin` 并编译为插件 DLL 放入 `plugins/` 目录（被 `.gitignore` 忽略），即可无缝接入 CLI、Web 与 MCP，输出期望威力（EP / EP/s）、GCD 覆盖率、卡 GCD 时长、量谱溢出、团辅占比与交互式 HTML 时间轴报告。未安装外部插件时自动使用内置公开示例插件 `PromeSim.Adapters.Sample`。
2. **多核并行参数矩阵扫描（`sweep`）**：基于 `AsyncLocal` 并发隔离，同时对比不同技速档位、起手方案、突进保留策略在木桩、2 分钟团辅本和上天停手本上的表现。
3. **Beam Search 理论最佳循环寻优（`optimize`）**：在合法动作空间内搜索时间感知的理论最高期望威力循环（支持上天前泄资源、上天准备动作与防吞伤害判定），并与当前 ACR 适配器同条件直接对比。
4. **七大绝境战 & 自定义副本仿真（`/ultimates.html`）**：内置 7 个绝境战共 28 份不同击杀时间的真实 FFLogs 时间轴，支持等级同步（Lv70/80/90/100）与上天/转阶段/结束时间微调。
5. **自动减伤与排奶规划系统（`/mitigation.html` + `mitigate`）**：基于 FFLogs 真实 `damage-taken` 原始伤害、129 条 7.x 减伤与治疗技能库及 28 份七绝本跨日志防遗漏图鉴，自动求解 8 人团减、死刑策略（无敌/换 T 先后手/双 T 同吃）与最小化 GCD 税排奶轴。
6. **大版本技改快速适配（`extract` + `diff`）**：读取本地客户端 `sqpack` 导出版本快照并自动对比版本变更，大多数数值改动只需更新 `data/jobs/*.json`。

## 项目结构

- `src/PromeSim.Core` — 职业无关的确定性离散事件仿真引擎（DES）、FFXIV 7.x 暴直期望与必暴直溢流数学、副本时间轴、并行参数扫描、Beam Search 寻优器、两阶段减伤与排奶求解器（`Mitigation`）、`IAcrAdapterPlugin` 插件契约与 `AcrPluginRegistry` 运行期加载器、HTML 时间轴导出器。
- `src/PromeSim.Data` — `Lumina` 离线 `sqpack` 提取器、跨版本 Patch Diff 工具、DalamudMCP 实机属性读取、FFLogs 副本时间轴/回放/Boss 伤害提取器（`FflogsDamageExtractor`）。
- `src/PromeSim.Jobs` — 覆盖全部 21 个 FFXIV 7.x 战斗职业的可扩展规则模块注册中心（`IJobModule` + `JobRegistry`，含 `WAR/PLD/DRK/GNB`、`MNK/DRG/NIN/SAM/RPR/VPR`、`BRD/MCH/DNC`、`BLM/SMN/RDM/PCT`、`WHM/SCH/AST/SGE`）。
- `src/PromeSim.HostShim` — 基于 `AsyncLocal<SimHostContext>` 的纯托管 PromeRotation / Dalamud / FFXIVClientStructs 伪宿主（含全 21 职业 `JobGaugeHelper`），供外部 ACR 插件共享引用并支持多核并行隔离。
- `src/PromeSim.Adapters.Sample` — 公开内置参考 ACR 插件（支持全部 21 个战斗职业），既保证仓库开箱即用，也可作为编写外部私有 ACR 插件的模板。
- `src/PromeSim.Cli` — 命令行入口（全部核心命令支持 `--json`、`--adapter <id>` 与 `--plugin <dll|dir>`）。
- `src/PromeSim.Mcp` — 标准 stdio MCP Server，供 AI 助手直接调用多场景套件、扣分诊断、理论寻优与人机共享实验账本。
- `src/PromeSim.Web` — 本地 Web 工作台，包含主工作台（`/`）、绝境战与自定义副本仿真页（`/ultimates.html`）以及 8 人横向减伤与排奶规划页（`/mitigation.html`），纯 `.NET 10` Minimal API，零 npm 依赖。
- `tests/PromeSim.Tests` — 公开核心引擎、职业状态机、插件加载器与减伤求解器确定性测试。
- `data/jobs/` — 全部 21 个战斗职业的声明式战斗规则配置（威力/冷却/充能/动画锁）。
- `data/suites/` — 全部 21 个战斗职业的默认多场景基准套件配置（`<job>_default.json`）。
- `data/encounters/` — 七大绝境战 28 份不同击杀时间真实副本时间轴（`ucob/uwu/tea/dsr/top/fru/dmu`）。
- `data/damage/` — 七大绝境战 28 份 Boss 伤害事件轴与跨日志全技能图鉴（`ultimate_boss_skills.json`）。
- `data/mitigation_skills.json` — 覆盖 4T / 4H / 全 DPS 的 129 条 7.x 减伤、护盾与治疗规则表。
- `plugins/` — 本地外部/私有 ACR 插件 DLL 目录（已加入 `.gitignore`，不会提交至公开仓库）。

## 环境要求

- **.NET 10 SDK**（`net10.0`，Windows / Linux / macOS 均可构建离线仿真核心；读取游戏内实机面板与本地 `sqpack` 需 Windows 客户端路径）。
- Web 交互式工作台（`PromeSim.Web`）为纯原生 HTML/CSS/JS，**零 npm / Node.js 运行时依赖**。

## 构建与常用命令

```powershell
# 编译整个公开解决方案（零私有依赖）
dotnet build PromeSim.slnx

# 运行公开核心测试套件
dotnet run --project tests\PromeSim.Tests\PromeSim.Tests.csproj

# 查看已加载的 ACR 适配器插件（含 BuiltIn sample 与 plugins/ 下的外部插件）
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- plugins

# 启动本地 Web 工作台（默认 http://127.0.0.1:5188，含 /ultimates.html 与 /mitigation.html）
dotnet run --project src\PromeSim.Web\PromeSim.Web.csproj

# 提取/查看七绝本 Boss 伤害事件轴并运行自动减伤与排奶求解
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- timeline aggregate-damage
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- mitigate --damage dmu_nl8j_f21 --timeline dmu_nl8j_f21 --top 25

# 运行单场景仿真并导出交互式 HTML 时间轴
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- run --job WAR --encounter raid --sks 420 --duration 390 --html reports\war_raid.html

# 运行多场景基准套件与扣分诊断
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- suite --job WAR
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- diagnose --job WAR --scenario raid_3gcd_600

# 多核并行参数矩阵扫描 & Beam Search 寻优
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- sweep --job WAR --encounter raid --duration 390
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- optimize --job WAR --encounter raid --duration 180 --sks 420 --beam 48

# 从本地客户端离线提取技能/状态快照并做跨版本 Diff
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- extract "<YourFFXIVPath>\sqpack"
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- diff data\snapshots\old.json data\snapshots\latest.json
```

## 适用边界与说明

- **支持生态**：`PromeSim.HostShim` 内置 `PromeRotation` / `Dalamud` / `FFXIVClientStructs` / `Lumina` 战斗决策面替身与全 21 职业 `JobGaugeHelper`。本项目面向拥有自身 ACR 源码的开发者，通过独立私有项目实现 `IAcrAdapterPlugin` 并只读链接战斗决策源码接入离线仿真与优化（非 PR 框架可通过实现 `IAcrAdapterPlugin` 自行桥接），不支持直接加载闭源或混淆的整包编译产物 DLL。
- **数学与模型定位**：核心采用确定性单人离散事件期望威力模型（支持暴直期望与必暴直溢流、3s DoT 快照、2m 团辅与上天停手）。对于强暴击随机/吃队友输出的职业（如武僧斗气、舞者团队伶俐、诗人诗心），离线数值最适合同条件 A/B 寻优与手法诊断，建议结合 FFLogs 回放校验（`replay`）交叉核对。

## 许可协议

本项目基于 [MIT License](LICENSE) 开源。

## 如何开发并接入外部私有 ACR 插件（不污染公开仓库）

详细步骤、代码示例、模拟/优化命令与排错请直接阅读完整指南：[docs/EXTERNAL_ACR_GUIDE.md](docs/EXTERNAL_ACR_GUIDE.md)。

七大绝境战仿真、Boss 伤害轴提取、跨日志图鉴与自动减伤排奶使用说明请阅读：[docs/MITIGATION_AND_ULTIMATES_GUIDE.md](docs/MITIGATION_AND_ULTIMATES_GUIDE.md)。

快速概览：
1. 在 `PromeSim` 仓库之外创建独立的私有类库项目（例如 `../MyAcr.PromeSimAdapter`），启用 `<EnableDynamicLoading>true</EnableDynamicLoading>`，引用 `PromeSim.Core` 与 `PromeSim.HostShim`（设置 `<Private>false</Private><ExcludeAssets>runtime</ExcludeAssets>` 以与主进程共享接口和 `SimHostScope`）。
2. 在你的私有项目中通过 `<Compile Include="..." Link="..." />` 只读链接你自己的 ACR 源码，实现 `IRotationDriver`（参考 `src/PromeSim.Adapters.Sample/SampleAcrAdapterPlugin.cs`）并导出一个无参构造的 `IAcrAdapterPlugin` 实现类。
3. 编译后将产出的插件 DLL 放入 `PromeSim/plugins/<your-adapter>/`（或设置环境变量 `PROMESIM_PLUGINS_DIR`，或命令行传 `--plugin <dll|dir>`）。
4. `PromeSim` 的 CLI / Web / MCP 在解析职业驱动时会**自动优先选用外部加载的插件**；无需修改公开仓库任何一行代码。

## 扩展新职业 / 适配大版本技改

1. 运行 `extract` 生成新版本快照，运行 `diff` 获取变更技能清单。
2. 更新或新增 `data/jobs/<job>.json`（或版本化文件 `<job>.<patch>.json`）。
3. 若涉及新职业或机制重做，在 `src/PromeSim.Jobs/` 新增一个 `IJobModule` 并在 `JobRegistry` 注册。
