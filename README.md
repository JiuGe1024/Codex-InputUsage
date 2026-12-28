# Codex InputUsage

在 Windows 版 Codex Desktop 的输入框旁实时查看输出速度、Token 用量、缓存命中率和可选的 5 小时额度余量。点击状态条可查看当前会话、逐轮耗时和历史用量。数据在本机处理，无需开启 CDP。

**[下载最新版 · Windows x64](https://github.com/JiuGe1024/Codex-InputUsage/releases/latest/download/Codex-InputUsage-Overlay.exe)**　[查看发行说明](https://github.com/JiuGe1024/Codex-InputUsage/releases/latest)　[安装与启动](#快速开始)

| 浅色状态条 | 深色状态条 · 开启 5 小时额度 |
| :---: | :---: |
| ![浅色状态条](docs/images/strip-light.png) | ![深色状态条](docs/images/strip-dark.png) |

## 看懂一轮对话

| 上下文增长 | 耗时瀑布图 | 主轮与子代理 |
| :---: | :---: | :---: |
| ![上下文变化与压缩点](docs/images/context-growth.png) | ![并行工具耗时](docs/images/turn-waterfall.png) | ![展开主轮查看子代理](docs/images/agent-turns.png) |

以上三张图使用模拟数据，点击可查看大图。

- **上下文为什么变长了？** 在「当前会话」查看同一代理最近 12 轮的走势。每轮取最后一次记录的输入量。橙点标记压缩，分类旁的增减值为估算。
- **这一轮时间花在哪儿了？** 在「调用明细」悬停或点击某轮，对照首字等待、模型事件和工具执行。每行重叠时段只计一次，跨行可能并行，空白表示缺少对应事件。图中工具共执行 3.9 秒，其中 0.2 秒与模型事件重叠，工具独占 3.7 秒。
- **子代理消耗了多少？** 展开主轮查看各步骤，或切换到单个代理查看独立上下文。总览归并主会话与子代理，用量统计按会话汇总。
- **额度还剩多少？** 5 小时和每周额度卡同时显示剩余百分比、重置时间及本地记录的周期 Token 用量与缓存率。进度条下方的美元金额按各自重置周期累计，标注「部分」时仅包含可定价用量。Token 总量不能直接换算成额度百分比。

## 更多用量视图

鼠标在速度、Token 或缓存胶囊上停留约 250 毫秒即可查看趋势，移到另一项时直接切换，移出后收起。速度、Token 与缓存图均取当前会话最近 20 轮的可用记录。速度图每轮一个点，跳过缺少有效速度的轮次，生成中只更新当前轮。5h 胶囊不弹卡。左键打开详情，内容较长时可滚动查看。

| 当前会话 | 调用明细 · 总汇总 | 用量统计 |
| :---: | :---: | :---: |
| ![当前会话](docs/images/popover-session-light.png) | ![会话走势和模型占比](docs/images/popover-turns-summary-light.png) | ![历史用量与模型排行](docs/images/popover-usage-hover-dark.png) |

右击状态条或托盘图标可自定义显示项。进入「调用明细 → 总汇总」查看会话走势、趋势拟合和各模型的 Token 构成。「用量统计」支持自定义日期范围、模型排行和高消耗会话排行。

### 热力图、日报与模型对比（本地预览）

在「用量统计」的第二排切换视图。

- **热力图与日报**支持最近 90 天、半年和一年，按 Token、费用、轮数或活跃时长着色。鼠标悬停查看当天数据，单击固定日报。日期按本机时区划分。Token 和费用按响应时间统计，轮次和耗时计入该轮最后一次响应所在日。包含子代理与自动审查。只有 SQLite 总量而没有响应明细的记录保留在概览中，不分摊到日历。
- **模型对比**可选近 7 天、近 30 天或全部。点击右侧切换推理档位。每个线程的轮次独立计数，按记录的模型分组。速度和首字等待各自显示有效样本数、算术平均值、中位数和第 90 百分位。每轮费用仅以可定价轮次为分母。活跃时长累计已完成轮次扣除工具独占时间后的时长，并行工作可能重叠。
- **上下文压缩**在「调用明细 → 总汇总 → 上下文」查看。橙色标记表示有明确压缩事件，悬停查看压缩前与下次记录的输入量及差额。同轮多次压缩显示最后一组已配对数值。蓝色圆环标出相邻样本中增长最多的一轮。

### 控制中心（本地预览）

点击常驻条后选择「控制中心」。点击显示项切换可见性，点击顺序栏的项目可将其移到最前。本轮和累计共用 Token 胶囊。主题、强调色、胶囊字号、悬停延迟、淡入动画可以独立调整。低余量提醒默认关闭，开启后在当前运行期间按 5h 与周额度各自的重置时间提醒一次。只使用实际剩余百分比。

设置保存在 `%LOCALAPPDATA%\CodexInputUsage\settings.json`。点击「编辑价格」会在同目录创建或打开 `prices.json`，用模型原始 ID 作为键，按美元/百万 Token 填写 `input`、`cache`、`output`，单价保留最多两位小数。保存后点「重新加载」。未覆盖的模型沿用内置价格，格式错误时保留本次运行中上次生效的价格。重新加载会按新单价重算已有记录。

向下滚动可查最近 8 条状态变化，包含停靠、隐藏原因、匹配方式与 UIA 耗时，只在内存中保留。同目录 `launches.txt` 最多保留四次启动时间和上次退出状态，无会话标题或正文。

### API 等值费用（本地预览）

「用量统计」左上角可在 Token 和费用之间切换。趋势、模型排行和会话 Top 5 跟随切换。「当前会话」展示最近一轮及累计估算，在「调用明细」选中轮次可看单轮估算。

按 [OpenAI 公开标准短上下文价](https://developers.openai.com/api/docs/pricing/) 的 [2026-12-23 本地快照](src/overlay/ApiCost.cs) 统一折算历史文本 Token，不代表订阅扣款或实际执行模型。新输入、缓存读取和输出分别计价，推理包含在输出中。缓存节省是假设缓存读取全部改按新输入计价时的差额。不含长上下文、加速、缓存写入或额外工具费用。

只使用轮次记录中的模型 ID。缺少明细、模型或定价的部分仍计入 Token，用量页标明已估算的 Token 占比。会话排行只列有可估算用量的会话，工作子代理归入主会话。

## 快速开始

### 下载 Release 直接运行

1. 在 [GitHub Releases](https://github.com/JiuGe1024/Codex-InputUsage/releases/latest) 的 Assets 中下载 Windows x64 版 `Codex-InputUsage-Overlay.exe`。
2. 打开通过 Microsoft Store 安装的原生 Codex Desktop，双击下载的 EXE。切回 Codex 窗口，浮层会停靠在输入框工具栏。
3. 需要关闭时，在 Windows 系统托盘中右击 Codex InputUsage，选择「退出 Codex InputUsage」。

**从旧版升级**时，先在托盘退出浮层，再用新版 EXE 替换原路径下的同名文件并启动。

手动运行只需要 EXE。若要随 Codex 自动启动，请下载或克隆完整仓库，把 Release 的 EXE 放进仓库内的 `outputs/`，再进入下文的「注册随原生 Codex 自动启动」。自动启动需要 Node.js 和仓库内的 `scripts/`。

### 从源码构建

仅需 Windows 自带的 .NET Framework 4.x `csc.exe`，无需额外 SDK 或 NuGet 依赖：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Build-OverlayPrototype.ps1
```

产物输出至 `outputs/Codex-InputUsage-Overlay.exe`。

### 注册随原生 Codex 自动启动

需要本机已安装 Node.js（用于运行无工具 MCP 伴随脚本）：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Install-AutoStart.ps1
```

卸载伴随启动（同时清理历史注册表项）：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Uninstall-AutoStart.ps1
```

也可直接在常驻条或系统托盘右键菜单中切换“跟随原生 Codex 自动启动”。

### 离线自检与离屏预览

```powershell
.\outputs\Codex-InputUsage-Overlay.exe --self-test
```

自检报告与明暗双主题、150% DPI 各页签预览图输出至 `work/`（不干扰正在运行的浮层实例）。

## 隐私与安全

浮层通过 Windows UI Automation 定位输入框，并结合本机 IPC 或会话标题、可见正文匹配当前会话。无法唯一匹配时显示 `--`。识别到 Dot 时，状态条和详情面板会隐藏并暂停会话匹配。切回 Codex 后自动恢复。

正常启动默认不记录常规诊断日志，也不截屏。浮层在本机处理用量和会话匹配数据。需要排查时，可传入 `--diag` 写入脱敏定位日志，或传入 `--diag-capture` 单独保存首次停靠区域截图。文件保存在 `%LOCALAPPDATA%\CodexInputUsage`。截图可能含屏幕上的会话信息。

## 目录结构

```text
src/overlay/                  # 伴随浮层全部 C# 源码
scripts/
  Build-OverlayPrototype.ps1  # 零依赖 csc.exe 构建脚本
  Install-AutoStart.ps1       # 注册 ~/.codex/config.toml 无工具 MCP 伴随入口
  Uninstall-AutoStart.ps1     # 移除伴随入口
  codex-mcp-companion.mjs     # 无工具 stdio MCP 伴随拉起脚本
docs/images/                  # 自述文件展示用高清界面预览图
outputs/                      # 构建产物（Git 忽略）
work/                         # 诊断日志、自检报告与离屏预览图（Git 忽略）
```

## 项目文档

- [STATE.md](STATE.md)：当前架构、模块职责与运行约束
- [TASKS.md](TASKS.md)：迭代里程碑与任务清单
- [VALIDATION.md](VALIDATION.md)：实测验证记录与验证边界
