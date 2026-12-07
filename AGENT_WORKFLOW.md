# PromeSim AI + 人类协同优化工作流指南 (`AGENT_WORKFLOW.md`)

本仓库支持两套零摩擦协同界面：
- **AI 助手**：通过 **`PromeSim.Mcp`（stdio MCP Server）** 或 **`PromeSim.Cli --json`** 运行多场景套件、扣分诊断、理论寻优与门禁自检。
- **人类开发者**：通过 **`PromeSim.Web`（http://127.0.0.1:5188）** 实时审阅 AI 提交的实验、对比双时间轴、点击「批准并晋升基线」或「驳回并写批注」。

---

## 1. 将 `PromeSim.Mcp` 挂入你的 AI 工具（可选）

标准 stdio MCP 配置示例（将 `<PromeSimPath>` 替换为你的本地仓库路径）：

```json
{
  "mcpServers": {
    "promesim": {
      "command": "dotnet",
      "args": [
        "run",
        "--project",
        "<PromeSimPath>\\src\\PromeSim.Mcp\\PromeSim.Mcp.csproj"
      ]
    }
  }
}
```
*(若想免去每次启动编译，可先 `dotnet build`，改为运行 `bin/Debug/net10.0/PromeSim.Mcp.dll`。外部私有 ACR 插件 DLL 放到 `plugins/` 或通过 `PROMESIM_PLUGINS_DIR` 环境变量指定后会自动加载。)*

---

## 2. 默认三场景基准套件 (`data/suites/*_default.json`)

| 场景 ID | 说明 | 时长 | 团辅对齐 |
|---|---|---|---|
| `dummy_600` | 木桩 10 分钟 | 600s | 无团辅 |
| `raid_2gcd_600` | 2m 团辅（2GCD 开团辅） | 600s | 5.0s 起严格每 120.0s 对齐，持续 20s |
| `raid_3gcd_600` | 2m 团辅（3GCD 开团辅） | 600s | 7.5s 起严格每 120.0s 对齐，持续 20s |

默认硬门禁规则：
- 加权综合 `EP/s` 不低于基线（`>= 0.0%`）；
- **任意单场景退化不得超过 `-0.30%`**（防止只过拟合单一木桩）；
- 卡 GCD 增幅 `<= 100ms` 且量谱溢出不得增加。

---

## 3. AI 标准优化闭环（CLI `--json` / MCP 通用）

1. **确认已加载的外部 ACR 插件与人类基线**：
   - MCP：`sim_list_adapters()` + `sim_get_human_feedback()`
   - CLI：`dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- plugins --json` + `exp feedback --json`
   - 若游戏开着且需要按玩家当前实机配装面板测算，可先调 `sim_read_live_player()` 或 CLI `live-stats --json`（自动连本地卫月 MCP `http://127.0.0.1:18777/mcp`）。
2. **定位扣分根因**：
   - MCP：`sim_diagnose(scenarioId="raid_3gcd_600")` + `sim_optimize(scenarioId="raid_3gcd_600")`
   - CLI：`dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- diagnose --scenario raid_3gcd_600 --json`
3. **修改外部私有 ACR 代码、重新编译插件并跑套件硬门禁**：
   - 重新编译你的私有适配器项目（自动更新 `PromeSim/plugins/` 下的 DLL）；
   - MCP：`sim_run_suite(compareBaseline=true, saveAsExperiment=true, experimentName="...", authorNote="...")`
   - CLI：`dotnet run --project src\PromeSim.Cli\PromeSim.Cli.csproj -- suite --json --save-exp "exp-name" --note "优化说明"`
4. **交由人类审批**：
   - 仅当 `gate.passed == true` 时通知人类开发者打开 `PromeSim.Web`（工作流总控台）审阅实验；
   - 人类点击 **「批准设为新基线」** 或 **「驳回并写批注」** 后，下一轮循环自动继承最新基线与驳回约束。
