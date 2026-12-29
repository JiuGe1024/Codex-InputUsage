# Codex InputUsage 当前状态

更新于 2026-12-30。独立仓库维护（面向 Windows 原生 Microsoft Store 版 Codex Desktop 的无 CDP 伴随浮层）。

## 接手摘要

- 本机正式浮层已部署控制中心固定页脚，提供项目主页、检查更新和问题反馈，悬停显示完整网址。候选版页脚从程序集读取版本号。

- 正式浮层已增加 ChatGPT 工作模式过滤。用户实测进入工作模式隐藏，切回 Codex 恢复。

- 标题栏白色 Dot 和控制中心「Dot 伙伴」开关已部署到正式浮层。按用户参考图用 GDI+ 绘制，见 `src/overlay/HeaderMotion.cs`。使用主会话的真实任务、工具调用与压缩事件，详见 [验证记录](VALIDATION.md)。

- GitHub 已发布 [v1.2.0](https://github.com/JiuGe1024/Codex-InputUsage/releases/tag/v1.2.0)（`507fbb2`）。[v1.3.0 发布说明](docs/releases/v1.3.0.md)及单文件附件已准备，本地路径为 `work/release-v1.3.0/outputs/Codex-InputUsage-Overlay.exe`。尚未推送、打标签或发布。本机运行版本仍为之前的页脚更新版。
- `2a8bc36` 收紧当前会话布局。普通会话在 608 逻辑像素内显示最近五轮和底部明细。子代理选择栏可按需扩高，空间不足时允许滚动。
- `eeba112` 调整控制中心字号、按钮边框和诊断区高度。逐轮表头改为「上下文 / 推理 / 输出」，这里的输出仍为总输出减推理，计价和累计口径不变。
- 下一步见 [任务清单](TASKS.md)，验证范围见 [验证记录](VALIDATION.md)。界面入口在 `src/overlay/DetailPopoverForm.cs`，控制中心在 `DetailPopoverControls.cs`，通用按钮与分段控件分别在 `DetailPopoverUsage.cs` 和 `DetailPopoverTurns.cs`，交互自检在 `InsightChecks.cs`。
- 保留已确认的产品选择。速度趋势按最近 20 轮绘制，配额胶囊不弹卡。用量统计只保留概览和热力图与日报，保留概览内的模型排行。低余量提醒仅看实际余量，不做预测。

## 本地用量分析与控制中心（2026-12-28）

操作与统计口径见 [README](README.md#热力图与日报)。历史读取按文件偏移和尾部校验增量更新，后台保留计时解析状态，历史数据发布后不再修改其响应对象。价格版本变更触发汇总重建。完整文件读取仍发生在首次加载、文件回退或检测到替换时。未完成的行留到下一次更新。

## 悬停与详情样式（2026-12-28）

顶栏使用嵌入的桌面应用图标。已部署三项[悬停趋势](README.md#更多用量视图)。`src/overlay/StripHover.cs` 与常驻条共用槽位坐标和分层绘制，详情面板使用圆角卡片、分段页签和滚动位置提示。当前会话依次显示指标、上下文、额度和最近五轮。

## 本地修复（2026-12-27）

会话标题、绑定线程变化和周期性完整定位均从窗口根节点重新查找可见编辑器，优先选择有上下文圆环的底栏。空间不足时每 2 秒复查。新版 EXE 已替换，12 月 28 日更新时确认新版伴随进程已自动恢复浮层。故障记录见 [验证记录](VALIDATION.md)。

## 费用显示

已实现 [API 等值费用](README.md#api-等值费用)。默认展示 Token，费用视图在弹窗内切换。本机已替换并启动含额度周期费用的版本。

## 当前版本

v1.2.0 新增热力图与日报、控制中心、费用显示和胶囊悬停趋势，改进对话切换定位与意外退出恢复。延续 v1.1.1 的设计，在 5 小时和周额度卡显示周期缓存命中率。浮层通过主面板标题栏 UIA 控件判断 Dot，首次判定前暂不显示。正文和标题匹配共用一个后台任务，窗口或指纹变化后丢弃旧结果。缓存容量和重试策略的进一步优化留待后续。

本版支持按代理查看上下文增长、按轮查看耗时瀑布图。统计口径见 [README](README.md#看懂一轮对话)。

## 隐私与伴随启动

- 常规日志与首次停靠截图默认关闭，分别由 `--diag` 和 `--diag-capture` 开启。诊断日志保留坐标、耗时和匹配计数，异常报告仅记录类型、线程和堆栈。
- 伴随菜单和两份安装脚本共用 `CodexCompanionConfig`。启用前检查脚本、Node.js 和 Codex 配置，配置采用同目录原子替换，缺少依赖时仍可卸载现有配置。
- 会话正文缓存按 LRU 淘汰，上限为 32 条和 8 Mi 字符，进入待机时释放缓存。

## 指标口径

- 「当前会话」只有周额度时显示整行周卡，配额胶囊显示周余量。双窗口时 5h 和周余量并排显示本额度窗口已消耗的本地 Token 及周期缓存命中率。两者按账号额度事件的实际窗口长度与重置时间、经响应 ID 去重后统计，数据就绪后才显示；窗口重置后仅统计重置时间之后的用量；缓存率仅基于有输入明细的响应按输入加权计算，无明细或窗口消耗为 0 时省略，空间受限时由一位小数降为整数。
- 常驻条累计与详情页「全部」包含当前主会话及其工作子代理。详情页可切换代理，查看各自的十通道上下文，或在调用明细中展开主轮及其归属子步。历史 rollout 缺失时显示 SQLite 累计量。
- 「用量统计」包含工作子代理和自动审查用量。会话数只计主会话，Top 5 将工作子代理归到根会话，自动审查计入账号及模型用量。

- 额度来自本地 rollout 的 `token_count.rate_limits`。账号快照只有在事件时间不早于当前会话快照时才覆盖。详情卡显示距观测时间的间隔，重置显示仍为 `100%` 与「已重置」。
- 生成中 TPS 为已记录输出与暂估活跃时间的比值，无可用样本时保留上一完成轮的速度。单轮速度为输出 Token 除以活跃时间。可确定轮次边界时，活跃时间为总耗时扣除纯工具耗时，后者是裁剪到轮次的工具区间并集减去与模型区间的交集。会话速度以参与计算的输出量和活跃时间各自求和后相除。
- 首字延迟取自 rollout 的 `time_to_first_token_ms`。本轮验证使用合成事件，未与真实 SSE 首字流对照。
- 上下文总量取自 Codex 记录的输入量。十通道基于本地条目分类估算，有可用权重时按 Hamilton 最大余数法归一至官方总量。估算剔除推理密文与图片 Base64 编码体，保留摘要和自然语言文本。

## 核心架构（无 CDP 路线）

产物 `outputs/Codex-InputUsage-Overlay.exe`（.NET Framework 4.x `csc.exe` 零外部依赖构建，约 325 KB）随 Windows 原生 Microsoft Store 版 Codex Desktop 伴随运行，源码全部位于 `src/overlay/`（26 个模块）：

| 模块 | 职责 |
|---|---|
| `src/overlay/CodexIpcMonitor.cs` | 可选只读连接 `\\.\pipe\codex-ipc`（先 `WaitNamedPipe` 快速探测，无管道时退避至 15s 且不触发无效唤醒）；旧版 Codex 有管道时维护完整活跃订阅池，新版 Codex（`26.1117+` 已移除该管道）零开销静默退让 |
| `src/overlay/SessionMatcher.cs` | 优先使用 IPC 订阅池 + 前台 UIA；IPC 不可用时全量匹配本机真实用户会话（自动缓存 `state_5.sqlite`、已剔除 `Guardian review` 等子代理行）：先精确/截断前缀匹配标题（`本地+标题`），再对全部现存 rollout（头 256KB + 尾 2MB 语料缓存，最多 80 个）做严格正文消歧（`本地+正文`）；证据不足时拒绝猜测并清空显示 `--` |
| `src/overlay/CodexStateDb.cs` | 通过系统内置 `winsqlite3.dll` 只读查询 `~/.codex/state_5.sqlite`，精确主键查 `rollout_path` / `name` / `title` / `model` / `reasoning_effort`，列表查询自动排除 `{"subagent"...}` 内部子代理线程 |
| `src/overlay/AccountQuotaReader.cs` | 从本机最近的主会话和子代理扫描 Codex rollout 尾部，提取账号级实时 `rate_limits`（5h / 周额度 + `resets_at` + `credits`），确保查看旧对话时也显示此刻实时余额与重置倒计时 |
| `src/overlay/HistoryStatsReader.cs` | 后台读取 `state_5.sqlite` 未归档线程和可用 rollout。rollout 按文件长度与 UTC 写入时间缓存，按响应 ID 去重并用响应时间归桶。缺少明细的会话按 SQLite 活跃时间和总量回退，计入覆盖统计 |
| `src/overlay/OverlaySettings.cs` | 持久化常驻条显示项偏好至 `%LOCALAPPDATA%\CodexInputUsage\settings.json`（含至少保留 1 项的防空保护） |
| `src/overlay/OverlayDpi.cs` | 封装宿主窗口 DPI 缩放与 96 DIP 逻辑坐标 / 物理像素互转工具 |
| `src/overlay/RolloutMetrics.cs` | 增量字节偏移解析 rollout JSONL：解析 `turn_context`（每轮模型/推理档位）与去重统计每轮上下文输入、思考/正文输出、会话累计 Token、缓存命中率、会话加权均速（Avg TPS）、模型短名归一化与额度重置归一；TPS 分母采用 `整轮耗时 - (工具区间并集 - 与模型重叠)`；解析 `world_state`/`response_item`/`additional_tools`/`compacted` 生成十通道上下文拆分并按 Hamilton 最大余数法等比缩放至官方 `ContextUsedTokens` |
| `src/overlay/SubagentMetrics.cs` | 按会话维护子代理增量 tracker，归并根轮并派生账号与会话界面所需的代理视图 |
| `src/overlay/DetailPopoverAgents.cs` | 代理作用域、上下文切换、溢出折叠和代理标记 |
| `src/overlay/ComposerDock.cs` | 几何定位（`ComposerDock`）与会话指纹（`ChatFingerprints`）双独立 MTA 线程解耦：几何通道使用 `CacheRequest` 批量预读子节点与一级子节点（异常安全回退）、50ms 纯坐标直更快路径、连续降级 350ms 防抖（30ms 复测）、`ProseMirror` 失败时批量 `Edit` 备用查询及可恢复 UIA 异常重试；指纹通道按已绑定 800ms / 未绑定 300ms 扫描并带最多 3 节点轻量标题变更检测，回写前核验版本、句柄、尺寸与 DPI |
| `src/overlay/HostWindowEvents.cs` | UI 线程进程外 Win32 `SetWinEventHook`：全局监听切窗/最小化（`<1ms` 隐藏与首帧恢复），按 Codex PID 精确监听 `EVENT_OBJECT_LOCATIONCHANGE` 驱动纯拖动平移。窗口尺寸或 DPI 变化时暂隐并重新测量。仅接受输入框底栏内的上下文圆环或模型按钮，坐标大幅跳变时连续两次读数一致才落位 |
| `src/overlay/StripForm.cs` | `WS_EX_LAYERED` + `UpdateLayeredWindow` 32 位预乘 Alpha 透明渲染：Segoe UI Variable Text Semibold（带 Segoe UI 回退）、语义着色的 TPS 与矢量闪电、柔和主题蓝本轮/累计 Token 胶囊、语义缓存胶囊和可选配额胶囊。可见槽位以细竖线分隔，绘制与测量共用布局，支持右键配置与四档窄窗适配，纯平移走 `MoveFast`（`SWP_NOREDRAW` 零重绘） |
| `src/overlay/DetailPopoverForm.cs` | 点击状态条在上方展开监控卡片（四页签共用 `540×608` 逻辑尺寸、12 DIP 外圆角、`WS_EX_NOACTIVATE`）：顶部带矢量图标的「当前会话 / 调用明细 / 用量统计 / 控制中心」三页签切换、标题栏模型徽标与「钉住」开关、点击外部/`Esc` 自动收起；会话页含 2×2 指标卡（输出速度与会话平均速度并列）、双列实时额度卡与十通道上下文卡 |
| `src/overlay/DetailPopoverTurns.cs` | 「调用明细」页签的「总汇总」视图绘制与交互：展示平滑会话走势、OLS/LOESS 趋势拟合与置信带、四段 Token 占比模型卡，多模型时支持单击卡片锁定/解除拟合 |
| `src/overlay/DetailPopoverUsage.cs` | 「用量统计」页签绘制与交互：支持今天、1 天、7 天、30 天、全部与自定义 6 档切换及纯 GDI+ 日期步进/滚轮调节，包含 2×3 用量总览、平滑面积趋势图与分项悬停卡片、模型排行及所选时段 Top 5 会话 |
| `src/overlay/OverlayCharts.cs` | 共用水平张力三次贝塞尔曲线、渐变面积和拟合置信带，控制点约束使曲线保持在相邻样本值之间 |
| `src/overlay/SessionAnalytics.cs` | 按模型聚合轮次、四段 Token、加权 TPS、平均首字和缓存命中率。趋势样本较少时使用 OLS，较多时使用高斯核局部线性拟合 |
| `src/overlay/CodexTheme.cs` | 读取 `~/.codex/config.toml` 的 `appearanceTheme`（回退系统主题），提供明暗双主题与十通道上下文色板 |
| `src/overlay/UsageStatsChecks.cs` | 用量统计日期预设、多源防重计归桶、平滑曲线与多 DPI 交互的离线自检逻辑 |
| `src/overlay/Program.cs` | 协调所有子系统、单实例互斥锁、系统托盘、`FileSystemWatcher` rollout 实时监听、`SyncNow` 先落位后匹配与切回异尺寸/异 DPI 暂隐防护、`AppDomain.UnhandledException` 诊断日志、`--exit-with-codex` 自动退出与 `--self-test` 全量自检 |

弹窗统一使用模型短名，例如 `6.2sol · 中`、`6Astra`。解析、会话匹配、历史聚合和诊断使用原始模型 ID。

## 额度显示与 DPI

- 常驻条与详情额度卡共用 `MetricFormatter` 的归一化规则。已有用量且重置时间到达时显示 `100%`，详情显示「已重置」。原始用量与重置时间继续保留，缺用量时显示 `--`。
- 常驻条、三页签弹窗和 UIA 定位边距按宿主 Codex 窗口 DPI 缩放。内部布局与命中检测使用 96 DPI 逻辑坐标，窗口、UIA 矩形和外部点击使用物理像素。宿主 DPI 变化时重新测量并重绘。
- 弹窗使用 12 DIP 外圆角。高度受限时，当前会话、用量统计和调用总汇总允许滚动正文，调用明细的子工具栏固定在页签下方。按轮表格根据可用高度减少可见行数。极窄工作区容不下完整宽度时，弹窗按可用宽度等比收缩。

## 原生伴随启动机制

- 不写 Windows 开机自启注册表（已清理历史 `HKCU\...\Run\CodexInputUsageOverlay` 项）。
- 通过 `scripts/Install-AutoStart.ps1` 在 `~/.codex/config.toml` 注册无工具 stdio MCP 伴随入口 `[mcp_servers.codex_input_usage]` -> `scripts/codex-mcp-companion.mjs`（`tools/list` 返回空数组，零模型上下文开销）。
- 原生图标打开 Codex 时自动拉起 `outputs/Codex-InputUsage-Overlay.exe --exit-with-codex`，Codex 退出后浮层按原有宽限期自动退出。伴随脚本每 3～4 秒检查一次 %LOCALAPPDATA%/CodexInputUsage/overlay.pid。单实例持有者写入进程号，正常退出写入停止标记。进程号失效时存活的伴随脚本重新拉起浮层，连续启动失败时退避。手动退出后同一父进程下的伴随实例尊重停止标记。

## 关键约束与已知限制

- 隔离桌面环境无法直接枚举真实交互桌面 `Default` 的窗口；编译、自检、IPC 抓包和离屏渲染可在命令行完成，真实桌面停靠/拖动/点击验收需在用户交互桌面执行。

## 构建与常用命令

- 构建：`powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Build-OverlayPrototype.ps1`
- 离线自检与预览渲染：`outputs/Codex-InputUsage-Overlay.exe --self-test [<rollout.jsonl>]`（报告与预览输出到 `work/`）
- 安装/卸载随原生 Codex 启动：`scripts/Install-AutoStart.ps1` / `scripts/Uninstall-AutoStart.ps1`
