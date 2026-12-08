# PromeSim — 绝境战仿真与自动减伤排奶指南

本文档说明 `PromeSim` 的**七大绝境战/自定义副本仿真**、**FFLogs Boss 伤害轴提取与跨日志防遗漏图鉴**、以及**两阶段自动减伤与排奶求解器（`MitigationSolver`）**的设计边界与使用方式。

---

## 1. 七大绝境战 & 自定义副本仿真（`/ultimates.html`）

- **内置 28 份真实绝境战时间轴**（`data/encounters/`）：覆盖全 7 个绝境战（每个绝本 4 份不同击杀时间），并自动同步对应等级的面板属性与技能特性：
  - `ucob` 巴哈姆特绝境战（Lv70）
  - `uwu` 究极神兵绝境战（Lv70）
  - `tea` 亚历山大绝境战（Lv80）
  - `dsr` 幻想龙诗绝境战（Lv90）
  - `top` 欧米茄绝境验证战（Lv90）
  - `fru` 光暗未来绝境战（Lv100）
  - `dmu` 妖星乱舞绝境战（Lv100）
- **时间感知 Beam Search 寻优（`RotationOptimizer`）**：
  - 接入 `EncounterProfile.GetLookahead(nowMs)`，感知距离上天与战斗结束的剩余时间。
  - 支持上天前泄资源、上天期间准备动作（例如画家在 Boss 不可选中期间画彩绘、过场眩晕期 `CutsceneStun` 禁止读条）、停手压血期（`DamageWeight = 0`）留爆发、以及防吞伤害判定（`ApplicationDelayMs`）。

---

## 2. Boss 伤害事件轴与跨日志防遗漏图鉴（`data/damage/`）

### 2.1 双事件精确提取（`FflogsDamageExtractor`）
FFLogs v1 `damage-taken` 对同一次命中通常会记录两条事件：`calculateddamage`（快照判定时刻）和 `damage`（实伤结算时刻，含完整 `unmitigatedAmount` 与 `absorbed`）。`FflogsDamageExtractor` 会：
1. 配对两条事件，记录精确的 **减伤快照时刻（`SnapshotSec`）** 与 **命中时刻（`HitSec`）**。
2. 自动分离物理平 A（`AutoAttacks`），并对 650ms 内同波次机制做聚簇与分类（`Raidwide` / `Tankbuster` / `StackOrSpread` / `BleedTick`）。
3. 分别计算非坦与坦克 75 分位原始未减伤数值（`NonTankRawDamage` / `TankRawDamage`），保留实测实伤（`ObservedActualDamage`）与实测倍率（`ObservedMultiplier`）。

### 2.2 跨日志全技能聚合（`BossSkillCatalogAggregator`）
由于单个通关日志可能因击杀速度、随机点名（RNG）或不同处理方式缺少部分技能，`data/damage/ultimate_boss_skills.json` 对七绝本 × 4 份日志（共 28 份）做了去重汇总：
- 区分 **`4/4` 必出技能** 与 **部分/RNG/慢杀机制**（例如 FRU 的 `Twin Silence (1/4)`、`Sinsmoke (3/4)`，DMU 的 `Shockwave (3/4)`、`Death Bolt (1/4)`）。
- 为每个绝境战选出技能最全的推荐日志（`RecommendedLogId`），并记录每份日志各自的缺失技能列表（`MissingSkillsByLog`）。

> **API Key 安全约定**：从 FFLogs 在线抓取消耗的 v1 API Key 仅通过 `--api-key` 参数、`FFLOGS_API_KEY` / `PROMESIM_FFLOGS_API_KEY` 环境变量或本机只读文件在运行期解析，绝不写入仓库或日志产物。

---

## 3. 两阶段自动减伤与排奶求解器（`MitigationSolver`）

### 3.1 技能规则库（`data/mitigation_skills.json`，129 条已验证技能）
- 覆盖 **4T（WAR / DRK / PLD / GNB）**、**4H（WHM / SCH / AST / SGE）** 与 **全 DPS 团辅/减伤/团盾**（牵制/昏乱/行吟/策动/武装解除/防守之桑巴/抗死/油性坦培拉涂层/神秘纹/真言/大地神的抒情恋歌/即兴表演/日光普照/不死鸟的祝福/苏生之炎等）。
- 完整区分 Lv70/80/90/100 特性差异（如 10s vs 15s 雪仇/牵制/昏乱、120s/10% vs 90s/15% 远敏团减、Lv50 无 HoT 野战治疗阵/坚角清汁、低等级原初直觉/盾阵/石之心/医济/自生/展开战术）。
- 支持同类互斥组（`StackGroup`）：双 T 雪仇、远敏 15%、双牵制/双昏乱不会在同一波重复叠加计算。

### 3.2 求解流程
- **Stage 1（减伤排轴）**：
  - 自动识别必须使用 **坦克 LB3（80% 减伤）** 的转场大伤害（`Raw > 2.5x SquishyMaxHp` 且 `ObservedMultiplier ∈ (0.05, 0.24]`）。
  - 按最受约束优先（MRV）先排高压与高频连波，优先使用 `GcdTax = 0` 的 oGCD 减伤与盾；在合法时间窗内搜索 **一技多波（Double-Dip）** 与 **提前施放（Early-Cast CD Lookahead）**，让关键技能的 CD 刚好转好应对下一波高压全屏。
  - 目标类减伤（雪仇/牵制/昏乱/武装解除）自动避开 `EncounterProfile` 的 Boss 上天不可选中窗口。
- **死刑集群 9 种打法策略（`TankbusterStrategy`）**：
  - `Auto`（自动，双 T 同吃自动兼容并可在当前坦大减/无敌全 CD 时兜底换坦）、`MtInvuln`（MT 无敌）、`StInvuln`（ST 无敌）、`SwapMtFirst`（换 T 各吃 `MT→ST`）、`SwapStFirst`（换 T 各吃 `ST→MT`）、`MtMit`（MT 硬吃）、`StMit`（ST 硬吃）、`BothMit`（双 T 同吃）、`BothInvuln`（双 T 无敌）。
- **Stage 2（连续血线仿真与排奶）**：
  - 正序模拟自然回血、已有 HoT、4.5s 内多段高频连击前瞻抬血，按最小化治疗 GCD 税（`HealerGcdTaxCount`）优先排入 oGCD 群奶，不足时再补 GCD 群奶/群盾；并在坦克无敌或死刑后残血时自动排入 `TankHealOgcd` 单保抬血（天赐/先天禀赋/泰然自若/深谋等）。
- **FFLogs 原伤校准透明边界**：
  - 个别机制在 FFLogs 中会将分摊/距离衰减前数值记入 `unmitigatedAmount`；仅当满足 `(Raw * ObsMult - ObsAct) > MaxHp * 1.15`（物理上无法由护盾解释）时才按实伤反推有效裸伤并标注 `按实伤校准`，正常高压全屏（如妖星 `Forsaken 528,787`）保持原值不稀释。

---

## 4. Web 规划页与 CLI / API 速查

### 4.1 Web 规划页（`http://127.0.0.1:5188/mitigation.html`）
- **两行式七绝本选择器**：第一行选 7 个绝境战，第二行选该绝本 4 份不同击杀时间日志（标出 `★最全` 并在当前日志缺失部分/RNG 技能时提示）。
- **Tab ① 8 人横向甘特图**：顶部 `Boss 伤害` 轨展示上天区间与绿/黄/红波次柱（点击死刑柱可直接切换打法）；点击泳道空白处直接弹出选技浮窗、拖拽技能条左右改时间并自动锁定重算；顶部胶囊栏可一键解除任意锁定。
- **Tab ② 逐波次血线与伤害表**：支持筛选全团/死刑/高压/异常，死刑首行内联切换 9 种打法，行末 `＋加技能` 两下给任意波次补技能。
- **Tab ③ 跨日志全技能图鉴（防遗漏）**：汇总多份日志的所有技能与覆盖率（`4/4` vs `RNG/部分`）。
- **抽屉工具**：`📖 技能库`（按同步等级查看全部 129 条技能）、`👥 阵容与血量`、`⬇ 导入 FFLogs`、`📋 导出减伤表`（Markdown / 群报点文本 / JSON）。

### 4.2 CLI 命令
```powershell
# 从 FFLogs 抓取单个战斗的 Boss 伤害事件轴
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- timeline extract-damage --report <CODE> --fight <ID> --id <custom_id>

# 查看本地已抓取的伤害轴高压波次
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- timeline inspect-damage dmu_nl8j_f21 --min-raw 150000 --top 30

# 汇总所有本地伤害轴生成跨日志全技能图鉴
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- timeline aggregate-damage

# 运行两阶段自动减伤与排奶求解（支持 --party / --squishy-hp / --tank-hp / --out / --json）
dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- mitigate --damage dmu_nl8j_f21 --timeline dmu_nl8j_f21 --top 25
```

### 4.3 Web REST API
- `GET /api/mitigation/timelines`：列出本地 Boss 伤害轴摘要。
- `GET /api/mitigation/skills`：获取 129 条减伤与治疗技能规则表。
- `GET /api/mitigation/catalog`：获取七绝本跨日志技能图鉴。
- `POST /api/mitigation/solve`：执行实时减伤与排奶求解（支持 `lockedCasts` 与 `tankbusterOverrides`）。
- `POST /api/mitigation/extract-fflogs`：在线抓取 FFLogs 伤害事件轴并保存至 `data/damage/`。
