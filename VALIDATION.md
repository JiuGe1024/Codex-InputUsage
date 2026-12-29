# Codex InputUsage 验证记录

更新于 2026-12-30。

## v1.3.0 正式发布

- GitHub 最新正式版为 v1.3.0。发布时远端 main 和标签均指向 `aa2cf0c`，通过 GitHub CLI 回下载的 EXE 与本地构建 SHA-256 一致。

- 2026-12-30 隔离构建的 Windows x64 EXE 为 455168 字节，文件版本 1.3.0.0。自检退出码为 0，检查项全部通过。哈希见[发布说明](docs/releases/v1.3.0.md)。
- 使用模拟数据检查会话、调用明细、控制中心和 Dot 工具状态的图片。实机覆盖范围见下文，未替换运行中的浮层。

## 控制中心项目链接

- 2026-12-30 已部署并确认进程响应。明暗预览和 100%、125%、150%、200% 缩放下的点击回调自检通过，覆盖滚动和短窗口。新版页脚已验证三个按钮的悬停提示和移出隐藏，悬停不会触发点击。测试拦截了跳转回调，未实际打开浏览器。

## 单周额度

- 2026-12-30 本机正式浮层已更新并确认进程响应。隔离构建和自检通过，模拟周窗口位于 primary（10080 分钟）或 secondary，检查旧双窗口数据清除、过期记录不覆盖和周胶囊余量。已检查整行周卡预览。
- 尚未用反馈用户的 Pro 账号实测。仅 primary 且缺少窗口时长时沿用 5 小时默认值。

## 产品模式过滤

- 2026-12-29 正式浮层已部署。用户实测切入 ChatGPT「工作」后隐藏，切回 Codex 后恢复。
- 复用 UIA 扫描，在聊天标题范围外识别左上角中英文模式切换按钮。未找到按钮时沿用原页面判定。正式程序读取当前中文 Codex 按钮返回 True。
- 隔离构建和自检通过，覆盖中英文标签、普通文本排除、退出排除页面后重新定位及会话重新绑定。英文界面未实机测试。

## 正式标题栏 Dot

2026-12-29 用户确认正式浮层联动有效。新增「Dot 伙伴」开关，四档缩放下的按钮命中、旧配置默认开启及独立配置读写自检通过。离屏窗口首次 Refresh 未触发绘制，显式绘制后验证开关、计时器、隐藏重开及命中区正常。上一版备份为 `work/overlay-before-dot-toggle-20261229-000406.exe`。正式版 SHA-256 为 `66C90AB420EDC92EF62D9EFED2C3ACAF992B3C6F8706209451D7553A43E3B047`。

2026-12-28 已备份旧版到 `work/overlay-before-dot-20261228-235404.exe`，替换后伴随进程自动恢复。当时 EXE 的 SHA-256 为 `DAB6A987B3DE41E82DCC61B28A4F28CEF21DD5788906053640AA9768B66F8BC5`。候选自检读取真实会话时识别到进行中的任务和待返回工具，合成测试通过并行配对、重复调用、完成、压缩与中止。真实会话离屏绘制测试中，扳手可见，23 次计时回调移动 39.1 逻辑像素。无独立审批等待事件，不依据等待时长猜测审批。

## 标题栏 Dot 预览

候选构建及离线自检通过。独立模拟窗口覆盖四页签 × 100%、125%、150%、200% 的布局检查，验证位移、点击反应及隐藏后停表。预览版工具动作依据完成区间变化，正式版改为按调用 ID 配对。上一版 1080p 显示、逐轮悬停和切换对话由用户确认通过。

## 控制中心可读性（2026-12-28）

明暗主题离屏预览检查通过。100%、125%、150%、200% 缩放下自检覆盖恢复显示项、主题、速度开关和滚动后重新加载。真实会话预览中「上下文 / 推理 / 输出」完整显示，输出列仍扣除推理。已替换本机浮层，未在实体 1080p 屏上目测。

## 当前会话紧凑布局（2026-12-28）

本地构建自检通过。真实会话 100% 和 150% 离屏预览均在 608 逻辑像素高度内显示上下文走势、两张额度卡、最近五轮及精确用量行。子代理选择栏按需增加高度，屏幕空间不足时保留滚动。伴随进程已恢复新版浮层，未手动逐行测试鼠标交互。

## 移除模型对比（2026-12-28）

用量统计保留等宽的概览与热力图日报。四档缩放切换、日期选择、日报轮数与活跃时长检查通过。首次实机悬停自检失败，未改代码的离线与实机复测均通过，未确认首次失败原因。已更新运行实例。

## 用量分析与控制中心（2026-12-28）

通过正式构建脚本和 `--self-test`。真实历史首读 258,986,438 字节 / 2990 ms，未变化的第二次刷新读取会话文件 0 字节 / 150 ms。另一次活动会话刷新 19,184 字节 / 140 ms。这是同版冷、热读取结果。临时文件追加测试只读 838 字节，覆盖分段 JSON、延迟模型信息、去重、截断、替换与旧快照隔离。

- 100%、125%、150%、200% 检查页签、时间范围、热力图选日、推理档位、控制项、滚动点击及标签宽度。用临时路径测试设置二次写入、单价有效和错误配置、计时统计与分位数。压缩图用模拟记录校验。
- 检查真实数据的热力图、日报、模型对比和明暗主题。正式 EXE 哈希与通过自检的版本一致，MCP 伴随脚本恢复了新进程。未在用户前台操作鼠标，未触发真实低余量通知、改写实际价格或切换自动启动。

## 字体调整后的单行排版（2026-12-28）

修复前「总Token」宽约 46.3 DIP，可用 44 DIP，年份宽约 31.5 DIP，可用 30 DIP。已将「总 Token」及年份的文字区域分别增至 56、36 DIP。100%、125%、150%、200% 的控件宽度与点击回归检查通过。真实历史预览确认汇总、起止年份均为单行，模拟长模型名及大数值检查顶栏和明细列。已更新本机运行版本。

## 悬停卡片与详情界面（2026-12-28）

- 顶栏图标已通过构建脚本嵌入单文件 EXE，浅深色预览验证通过。逐轮速度更新后已部署，伴随进程成功启动新版。

- 自检退出码 0。检查 100%、125%、150%、200% 命中、屏幕边缘、速度按轮取值、20 轮截断、无速度轮次跳过、切换会话、移出、详情互斥和 5h 排除。自检生成 work/preview-hover-Light.png 和 work/preview-hover-Dark.png 示例。
- 独立窗口测试实际创建三种分层卡片并随状态条收起。使用本机记录检查浅深色详情、用量统计和调用明细。未在用户前台移动鼠标验收。
- 部署文件与测试版本哈希一致。原进程停止后约 3 秒，由已运行的 MCP 伴随进程启动新版，确认进程响应和状态文件一致。

## 对话切换与伴随恢复（2026-12-27）

- 观察到 Codex 保持运行、多个 MCP 伴随进程存活而浮层进程缺失。新的伴随实例启动后浮层重新出现。未找到对应 Windows 崩溃记录，原进程退出原因未确定。
- 自检退出码 0，覆盖同窗口 A/B 往返的刷新判定、候选选择、Dot、几何跳变和短暂失效。当前真实窗口 ProseMirror 精确匹配为 0，合并查询三次均定位到同一上下文圆环。
- 隔离目录使用实际伴随脚本与模拟浮层进程，结束启动者及测试浮层后第二个伴随实例恢复成功。正常退出后存活实例及同父进程新增实例均未重启浮层。正式 EXE 替换后进程号与状态文件一致。
- 未直接切换用户对话复现，未在生产环境强杀新版浮层测试恢复。恢复需至少一个新版伴随实例存活。

## API 等值费用（2026-12-23，本地预览）

使用项目相同的 .NET Framework x64 编译参数另建预览程序，运行 `--self-test` 退出码 0。通过混合模型、推理计价、未知价格、重复响应、缺少模型、SQLite 总量回退、费用排行与 100% / 125% / 150% / 200% 切换测试。读取本机历史成功，检查了浅色总览、深色悬停、排行与逐轮预览。额度费用通过去重、窗口边界、重置、未定价和仅 SQLite 总量测试。已核对浅深色两张额度卡并替换常驻程序，文件哈希一致，新进程正常响应。复查时前台为 Antigravity，探针未找到 Codex 窗口，尚未验证前台停靠。

## 输入栏定位修复（2026-12-16，本地）

- 新版构建与自检通过。工具栏样例的输入框高度为 98、138、198 px，缺少可靠控件时不允许按输入框中心落位。回放覆盖工具栏外的图像、纯拖动、单次跳动、连续稳定的新位置和窗口缩放。
- 备份并替换本机 EXE 后，三次独立定位均得到 UiaContext，圆环和模型按钮的中心 Y 均为 913 px，输入框底部为 935 px。
- 本轮未实机重现 UIA 缓存越界，也未对新版完成连续拖动、跨屏和附图输入的交互验收。

## 额度周期缓存率

- 标准构建 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Build-OverlayPrototype.ps1` 退出码 0，0 错误、0 警告，产物 `outputs/Codex-InputUsage-Overlay.exe`（332,800 字节）。
- 默认 EXE 离线自检 `--self-test` 退出码 0，全部 16 组断言全为 `True`；其中 `quota_cycle_usage_tests` 新增 `cache_rate=True`，覆盖跨主会话/子代理/自动审查的输入加权缓存率、重复 `response_id` 去重、窗口重置清空、重置后新响应统计、无明细 SQLite 回退不虚报 `0%` 及空窗省略。
- 目视核对 96 DPI 浅色（`work/preview-agents-session-light-100.png`）及 150% DPI 明暗（`work/preview-agents-session-light-150.png`、`work/preview-agents-session-dark-150.png`，均为 `810×912`）：5h 与周额度卡顶行完整展示 `5h 余量 · 12.8M · 缓存 94.1%` 与 `周余量 · 148.4M · 缓存 89.6%`，中英文基线与分隔点对称，与右侧余量百分比保留充足留白。

## Dot 与会话匹配

- 本机宿主真实切换时，定位探针依次返回 Dot=True / UiaComposer、Dot=False / UiaComposer、Dot=False / UiaContext。
- 隔离构建自检退出码 0，覆盖标题栏标记、未知页面、Dot、空白对话、旧结果丢弃与切回恢复。
- 正式路径 EXE 三次模拟正文未命中，调用线程返回耗时 4.14、0.50、0.03 ms，含后台处理的总耗时 521、413、389 ms。该测试只衡量匹配调度，不代表弹窗完整延迟。
- 已重启本机浮层并复核 Codex 输入框定位；Dot 状态条隐藏与详情点击体验已于 2026-12-16 经用户实机复核确认。

## v1.1.0 发布验证

从 Git 导出的源码独立构建 Windows x64 EXE，`--self-test` 退出码为 0。上下文增长、压缩、并行耗时、会话重置、模型名称和子代理交互自检通过。本轮未复测真实多屏停靠。

## 额度周期与子代理验收

- 标准构建 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Build-OverlayPrototype.ps1` 退出码 0，0 错误、0 警告。运行中的旧产物占用文件时，先按同参数旁路编译并自检，再原子替换默认路径和复跑标准构建。标准产物 311,296 字节。
- 默认 EXE 的 `--self-test` 退出码 0，原有 13 组与新增 2 组全通过。周期测试覆盖默认及自定义窗口、两端边界、重置、缺失输入、跨线程去重和 SQLite 回退。子代理测试覆盖递归与防环、fork 继承上下文与增量偏移、根轮归属、汇总、SQLite 回退，以及 100% / 125% / 150% / 200% 的离屏点击。
- 本机只读验收通过。`db_account_usage available=True`，主会话匹配候选 102 条，`guardianLeaked=0`。独立查询同一数据库确认未归档线程中有 11 条工作子代理和 599 条自动审查，主会话 102 条。
- 合成数据预览在 `work/preview-agents-*.png`，覆盖 96 DPI 和 150% 的明暗主题、额度卡、上下文片段、展开调用与用量排行。150% 弹窗为 810×912。无子代理样本 `work/preview-detail-light.png` 的会话布局无代理占位。
- 已更新磁盘上的默认产物。当前运行进程未重启，前台实际点击、真实高 DPI 屏幕、冷启动及账号窗口切换的实际刷新延迟待复核。

## 历史验证

## 已实测通过

### 1. 构建与零警告检查
- 命令：`powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Build-OverlayPrototype.ps1`
- 结果：退出码 0，0 错误 0 警告，最新产物 `outputs/Codex-InputUsage-Overlay.exe`（245,248 字节）。

### 2. 路由与零猜测会话匹配（`--self-test`）
- 单测结果：`match_tests pool=True header=True bodyTieBreak=True refuseAmbig=True disconnectClear=True localHdr=True localSingle=True localRefuseAmbig=True`
  - 多活跃流同窗订阅池（3 候选）保留完整不覆盖；
  - 标题唯一匹配锁定正确会话（`IPC+标题`）；
  - 同名对话通过可见正文唯一消歧（`IPC+正文`）；
  - 多候选且前台无法唯一确认时拒绝猜测并清空（`待确认`）；
  - IPC 断线且无前台 UIA 证据时立即清空旧值显示 `--`（`IPC 断线`）；
  - Codex `26.1117+` 无 `\\.\pipe\codex-ipc` 场景：`localHdr=True`（截断标题前缀匹配）、`localSingle=True`（单段长独有正文匹配）、`localRefuseAmbig=True`（同名无正文拒绝猜测）。
- 实机数据库过滤验证：`db_real_threads total=92 guardianLeaked=0 withRollout=19`（原 519 条 `Guardian review` 等子代理记录已完全剔除，不再挤占真实对话候选池）。
- 实机进程认证回归验证：当官方 Store 版 Codex 以非 AppModel 方式启动（`GetApplicationUserModelId` 返回 `15703` / `APPMODEL_ERROR_NO_APPLICATION`）时，通过 `QueryFullProcessImageName` 核验 `Program Files\WindowsApps\OpenAI.Codex_*__2p2nqsd0c76g0\app\ChatGPT.exe` 成功识别（`codexRunning=True`）。

### 3. 数据口径核对（对比原版 TokenBar 与 SQLite）
- 测试样本：`rollout-2026-11-08T14-31-26-01a1b9da-c9ed-7163-a8be-ef01576cc0aa.jsonl`（52 轮，含压缩历史）
  - 最近一轮：`811,833`（原版 TokenBar：`811.83k`），本轮缓存：`99.49%`（原版：`99.49%`）
  - 会话累计：`68,647,453`（原版 TokenBar：`68,647.45k`），累计缓存：`97.41%`（原版：`97.41%`）
  - TPS：修正后最近 6 轮稳定在 `40.9–50.2 tok/s`（最后一轮 `47 tok/s`，模型耗时 `43.7s` = 整轮 `45.9s` - 工具 `2.2s`），修复了旧口径遗漏工具调用参数生成耗时导致的 `350 tok/s` 虚高
  - 十通道上下文和：`271,654 == 官方 271,654`（`用户消息 87,226 / 模型回复 76,740 / 工具结果 74,370 / 系统提示词 16,532 / 系统工具 7,798 / 压缩摘要 5,824 / MCP 工具 2,082 / Skill 696 / 用户规则 386 / 子代理通知 0`）
  - 会话均速与模型徽标：`avgTps = 32.3 tok/s`，`model = gpt-6.2-sol (medium)` -> 显示 `6.2sol · 中`
  - 账号级实时额度覆盖：解析旧对话 `01a1b9da` 时，`AccountQuotaReader` 自动从最新落盘的 `01a1f999` 提取账号实时额度（`5h 余 22% · 1m 后重置`，`周余 48% · 21h 2m 后重置`）

### 4. MCP 原生伴随启动握手
- 执行 `scripts/Install-AutoStart.ps1`：已移除遗留 `HKCU\...\Run\CodexInputUsageOverlay`，写入 `~/.codex/config.toml` 的 `[mcp_servers.codex_input_usage]`。
- 执行 `node scripts/codex-mcp-companion.mjs` 握手测试：`initialize` 正常响应，`tools/list` 返回 `{"tools":[]}`，退出码 0。

### 5. 历史汇总与常驻条自定义槽位（`--self-test` + 实机验收）
- 历史汇总直读 SQLite（`HistoryStatsReader`）：`history todayTok=0 todayThreads=0 weekTok=248072443 weekThreads=13 avgDaily=35438920 allTok=2474582286 allThreads=92 models7d=2 top7d=5`（基于 `state_5.sqlite` 毫秒级聚合，已剔除子代理线程；今日 0 消耗空状态显示正常）。
- 常驻条槽位持久化与防空保护（`OverlaySettingsStore`）：`settings_test roundTrip=True guardLastSlot=True`；开启 `5h 配额余量` 胶囊渲染 `strip_quota5h_px=384x24`，窄窗自动降档生效。
- 离屏预览核对：`work/preview-detail-history-light.png`、`work/preview-detail-history-dark.png`、`work/preview-strip-quota5h-light.png` 明暗双主题排版清晰无截断。

### 6. 视觉与排版核对
- 离屏渲染预览（`work/preview-strip-light.png`、`work/preview-strip-dark.png`、`work/preview-detail-light.png`、`work/preview-detail-dark.png`）已逐张目视核对：
  - 常驻条完整档 `328×24px`（实机工具栏可用空位实测 `349px`），矢量琥珀金闪电、整数缓存柔色微胶囊、明暗主题均清晰无截断；
  - 详情面板标题栏模型徽标 + 钉住按钮、顶部「当前会话 / 今日与 7 日汇总」双 Tab、2×2 卡片（含均速与两位小数缓存率）、独立双列实时额度卡、十通道分段条与 2×5 清单、带拖拽滚动条及底部精确明细条的逐轮表排版对齐正常。
- 用户实机交互验收：用户已确认原生启动、停靠外观、对话切换、TPS 速度、本轮缓存率、十通道上下文、响应优化，以及新增的「今日与 7 日汇总」Tab 与常驻条右键显示项微调均体验正常。

### 7. 额度重置、DPI 与弹窗圆角

- 在仓库根目录运行 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Build-OverlayPrototype.ps1`，退出码 0，编译器 0 错误、0 警告。产物为 178,176 字节。
- `work/selftest-report.txt` 中，已有会话匹配与设置检查继续通过。新增 `quota_reset_tests future=True reset=True missing=True`。模拟原始用量为 14% 且重置时间到达时，常驻条输出 `[5h 100%]`，使用 `Good` 语义等级。
- 用同一份 25 轮日志对比基线 `9b1699e` 和新版。96 DPI 下明暗常驻条与紧凑条像素相同，完整档为 `332×24`，宽度随样本数字变化。三页弹窗尺寸相同，去掉 14px 外框后内部像素相同；新版四角像素透明。
- 目视核对四张 150% 预览，未见文字截断或重叠。
  - `work/preview-dpi150-strip.png` 为 `498×36`。
  - `work/preview-dpi150-session.png` 为 `810×987`。
  - `work/preview-dpi150-turns.png` 为 `810×810`。
  - `work/preview-dpi150-history.png` 为 `810×849`。
- 自检 `dpi_tests logicalHit=True workArea=True`。离屏模拟在 100%、125%、150%、200% 分别验证了窗口范围、圆角区域、页签点击、逐轮滚轮与拖动、受限视口滚动及末行命中。记录在 `work/dpi-qa-20261122-201132/dpi-interaction-check.txt`。
- 正式产物已启动，日志确认新版浮层进程识别了 Codex。只替换了 InputUsage 浮层进程。

### 8. 常驻条排版改版

- 正式构建退出码 0，编译器 0 错误、0 警告。既有 `match_tests`、`quota_reset_tests`、`settings_test`、`dpi_tests` 全通过。
- 新增 `strip_style_tests layout=True slots=True speedTiers=True repaint=True`，覆盖完整与紧凑档、窄窗省略及单值回退、单槽位、四档速度色与无数据色，以及显示数字相同但色阶变化时重绘。
- 用同一 25 轮真实日志比对 96 DPI 完整档，从 `332×24` 收窄到 `265×24`（约 20%）。紧凑档 `232×24`。本次额度为 94% 时，带 5h 胶囊的完整档 `331×24`。150% 完整档 `398×36`。
- 已目视核对 `work/preview-strip-light.png`、`preview-strip-dark.png`、`preview-strip-compact-light.png`、`preview-strip-quota5h-light.png` 与 `preview-dpi150-strip.png`。检查了字体、胶囊对齐、语义着色与矢量竖线。自 `a2a3b2b` 起，150% 的三页详情预览均为 `810×912`。
- 正式产物已部署，只重启 InputUsage 浮层。实际进程日志记录了单屏 96 DPI 启动和 Codex 识别。

### 9. 调用明细总汇总与模型短名

- 正式构建和 `--self-test` 均返回 0，编译 0 错误、0 警告。既有匹配、额度、设置、常驻条和 DPI 检查均通过。
- `model_name_tests normalized=True badge=True`。覆盖大小写、版本、代号、后缀、空白、非 GPT 模型和推理档位。
- `turns_summary_tests totals=True metrics=True groups=True trend=True cache=True interaction=True`。聚合测试验证四段 Token、加权速度、平均首字、缓存命中和缺省模型。拟合覆盖 0/1/2/5/12 点与缓存边界。离屏模拟使用实际绘制热区和鼠标处理函数，在 100%、125%、150%、200% 验证子视图切换、指标选择、滚动、锁定模型与解除锁定。
- 25 轮真实 rollout 的模型卡合计 39,287,962 Token，均速 24.3 tok/s，缓存命中 96.66%。历史预览来自真实 SQLite，近 7 日 17 个会话、2 个模型。目视核对明暗主题、混合模型示例与 150% 预览，单模型的三块卡片一屏完整呈现，三个主页面及调用总汇总的 150% 预览均为 810×912。
- 总汇总预览为 `work/preview-detail-turns-summary-light.png`、`work/preview-detail-turns-summary-dark.png`、`work/preview-dpi150-turns-summary.png`。混合模型预览使用同一真实样本的统计值并人为分配模型标签。
- 正式部署只替换 InputUsage 浮层（PID 25288 → 49480），日志确认新进程识别原生 Codex。部署时桌面前台为其他窗口，浮层按正常逻辑隐藏。新弹窗交互通过离屏模拟，未在前台 Codex 实点。

### 10. 用量统计与全弹窗平滑曲线

- 正式构建及 `--self-test` 均返回 0，编译 0 错误、0 警告。既有匹配、额度、设置、常驻条、模型短名、调用总汇总和 DPI 检查全部通过。
- `usage_stats_tests dates=True sources=True curves=True interaction=True`。覆盖六档时间与自定义起止反转、25 小时桶、7/30 日桶、长区间按月、rollout 重复响应与跨会话记录过滤、SQLite 回退和覆盖计数、四段 Token 守恒，以及空/单点/多点贝塞尔路径与无过冲控制点。
- 四档 DPI 离屏模拟使用实际弹窗绘制热区与鼠标处理函数。验证预设切换、日期字段选择、加减步进、滚轮调节、已确认区间保留、提交倒置日期与弹窗正文滚动。
- 桌面环境自测读到 96 个真实用户会话。最近 7 天按响应时间计得 232,513,343 Token、17 个会话、1,577 次调用，17 个会话均有响应明细。无明细回退由混合数据自测覆盖。
- 已目视核对明暗主题、1 天小时趋势、自定义筛选、滚动后的模型排行与 Top 5，以及 150% 用量统计和调用总汇总。150% 弹窗均为 810×912。预览位于 `work/preview-detail-history-*.png`、`work/preview-detail-usage-*.png`、`work/preview-dpi150-history.png` 及调用总汇总对应预览。
- 仅替换并重启 InputUsage 浮层（PID 49480 → 39196）。诊断日志确认新版于 19:12:53 通过 UIA 停靠原生 Codex。筛选交互与高 DPI 仍由离屏测试覆盖。

### 11. 用量趋势悬停卡片与浮层定位响应优化（`4363cf2` / `6c92964` / `97b3598` / `0c31cc8`）

- 正式构建与默认产物 `.\outputs\Codex-InputUsage-Overlay.exe --self-test` 均返回退出码 0，编译器 0 错误、0 警告。
- `work/selftest-report.txt` 全部 9 组自检断言全为 `True`：既有 8 组（`match_tests`、`quota_reset_tests`、`settings_test`、`strip_style_tests`、`model_name_tests`、`turns_summary_tests`、`usage_stats_tests`、`dpi_tests`）零回归；新增 `dock_perf_tests holdsTransient=True expires=True resets=True bypasses=True waitsForResize=True translates=True keepsFingerprints=True clearsFingerprints=True`，覆盖连续降级 350ms 防抖与重置、尺寸/句柄/DPI 变化旁路、异尺寸等待与纯平移偏移、同窗指纹保留与跨窗清空。
- 实机 `Default` 桌面运行日志（`work/overlay-diag.log`）与停靠截图（`work/overlay-diag-capture.png`）核实：新版准确停靠于 Context 圆环左侧并完成本地标题匹配；首次发现到 `anchor-applied` 由基线 `1.59s` 降至 `0.79s`（`geometryMs=161ms`），后续切回热路径 `geometryMs` 低至 `9ms–46ms`，连续多次切窗往返无崩溃、`dock-pending` 卡死或 `UiaComposer` 上跳。

## 实机复核结项

- 上述历史待复核项（真实 125% / 150% / 200% 及异 DPI 双屏下的停靠、跨屏重绘与弹窗交互；同窗连续切换多条对话与切回已改尺寸窗口的定位表现；以及 Dot 隐藏与详情点击表现）均已于 2026-12-16 经用户实机复核确认处理完成，无遗留阻塞项。


### 12. 隐私与伴随配置加固（2026-11-26）

- 标准构建成功，`--self-test` 退出码 0，既有九组及新组 `privacy_security_tests` 全为 True。新组覆盖诊断开关、实际匹配路径的日志脱敏、LRU 条目与字符上限、缓存清空、前置条件、含单引号路径和配置幂等。
- 安装、卸载脚本分别对临时 TOML 运行两次。独立 TOML 解析验证安装后的 Node.js 和脚本路径，卸载后临时配置与原文一致。
- 本机真实配置原先缺少伴随段。单测完成后经授权恢复，并解析前后配置确认其余设置一致。未重启 Codex，随原生应用冷启动和 GUI 菜单实点待验证。


### 13. 数据准确性与计算边界（2026-11-26）

- 标准构建通过，十三组自检全部为 True。新增 `quota_snapshot_tests` 覆盖事件时间、旧快照拒绝覆盖、新快照、四档更新时间和候选文件签名；`tps_timing_tests` 覆盖轮次范围裁剪、并行工具、模型重叠、15 分钟长工具、流式状态、加权速度与取消换轮；`context_channel_tests` 覆盖快慢路径、字段后置、压缩重建、编码降噪和十通道归一总量。
- 96 DPI 与 150% 合成预览均目视核查。额度更新时间 `7m前` 与重置倒计时、明细 `940s (工具 910s)` 均可完整阅读。150% 当前会话、按轮、总汇总和用量统计预览保持 `810×912`。
- 真实 SSE 首字时序和 Windows 前台点选未在本轮对照。标准输出初次被运行中的浮层占用，采用相同编译参数旁路构建验证，保留旧 EXE 后替换默认产物，再次运行标准构建成功。当前浮层进程未重启。
