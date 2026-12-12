# Codex InputUsage

面向 Windows 原生 Microsoft Store 版 Codex Desktop 的轻量伴随用量监控浮层（**无 CDP、零外部依赖、单个约 265 KB 可执行文件**）。直接从原生图标启动 Codex，浮层自动随行停靠在输入框工具栏，提供实时速度、Token、缓存命中率、额度余量、十通道上下文拆分、调用明细与总汇总，以及多时段用量统计。

## 界面预览

### 常驻状态条（明 / 暗主题与可选配额槽位）

| 浅色主题 · 默认槽位 | 深色主题 · 开启 5h 配额微胶囊 |
| :---: | :---: |
| ![浅色常驻状态条](docs/images/strip-light.png) | ![深色常驻状态条](docs/images/strip-dark.png) |

### 三页签监控卡片（150% DPI 渲染，点击查看大图）

| 当前会话 · 实时指标与十通道上下文 | 调用明细 · 会话走势与趋势拟合 | 用量统计 · 深色主题与分项悬停卡片 |
| :---: | :---: | :---: |
| ![当前会话监控卡片](docs/images/popover-session-light.png) | ![调用明细总汇总](docs/images/popover-turns-summary-light.png) | ![用量统计深色主题与悬停卡片](docs/images/popover-usage-hover-dark.png) |

## 核心特性

- **输入框工具栏无缝停靠与低延迟跟随**：通过 Windows UI Automation 定位 Codex 输入框底栏（Context 圆环左侧），以 `UpdateLayeredWindow` 32 位预乘 Alpha 透明层渲染，自动跟随 `~/.codex/config.toml` 明暗主题并按宿主窗口 DPI 缩放；通过进程外 Win32 `SetWinEventHook` 实现切窗 `<1ms` 隐藏/恢复与窗口拖动 60 FPS 零重绘跟随，后台采用几何定位与会话指纹双 MTA 线程解耦、UIA `CacheRequest` 批量预读、50ms 纯坐标直更快路径、350ms 连续降级防抖及切回异尺寸暂隐防闪跳。
- **紧凑常驻状态条与右键槽位自定义**：采用 `Segoe UI Variable Text Semibold`（回退 `Segoe UI`）、四档速度语义着色与矢量闪电、柔和主题蓝本轮/累计 Token 胶囊、语义缓存率胶囊与矢量细竖线分隔（四档窄窗自适应），支持在状态条或托盘右键菜单独立开关显示项（输出速度、本轮 Token、会话累计、缓存命中率、可选 `5h 配额余量` 微胶囊），偏好持久化至 `%LOCALAPPDATA%\CodexInputUsage\settings.json`。
- **零猜测会话绑定**：优先结合本机 IPC（若当前 Codex 版本开启）；针对 Codex `26.1117+` 移除 `\\.\pipe\codex-ipc` 的情况，自动过滤 `state_5.sqlite` 内部子代理线程并对本机全部真实会话做唯一标题或可见正文精确匹配，证据不足时拒绝猜测并显示 `--`。
- **三页签详情监控卡片**（左键点击常驻条展开/收起，统一 `540×608` 逻辑尺寸、12 DIP 圆角、支持宿主高 DPI 缩放、点击外部/`Esc` 自动收起与标题栏「钉住」开关）：
  - **当前会话**：输出速度与会话平均速度并列卡、本轮/累计缓存命中率（两位小数）、最近一轮与会话累计卡、账号级 5h / 周额度余量与重置归一倒计时卡、十通道上下文窗口拆分（按 Hamilton 最大余数法精确对齐官方值）。同一代理有两轮用量后，展示较上轮的变化与近 12 轮走势。每轮取最后一次记录的输入量，分项增减为估算，橙色圆点标记压缩后的采样轮次。
  - **调用明细**：顶部固定子工具栏切换「按轮查看」与「总汇总」——按轮表格展示模型短名、速度、首字延迟、上下文 / 思考 / 正文、Token 消耗与缓存率（支持滚轮、拖拽滚动条与底部精确明细条）。悬停或点击某轮查看耗时瀑布图，按同一时间轴对齐首字等待、模型事件、工具执行和子代理。各行耗时按区间并集计算，跨行可能重叠。工具独占耗时扣除了与模型事件重叠的部分，空白表示没有相应事件记录。总汇总展示平滑会话走势、OLS/LOESS 趋势拟合与置信带、四段 Token 占比模型卡（多模型支持点击锁定拟合）。
  - **用量统计**：支持今天 / 1 天 / 7 天 / 30 天 / 全部 / 自定义 6 档统计，结合 `state_5.sqlite` 与按时间戳缓存的 rollout 防重计聚合，提供 2×3 用量总览、平滑面积趋势图（含分项悬停卡片）、模型排行与所选时段 Top 5 高消耗会话。
- **原生无工具 MCP 伴随启动**：不写 Windows 开机自启注册表，通过 `~/.codex/config.toml` 的轻量无工具 stdio MCP 入口（`scripts/codex-mcp-companion.mjs`，`tools/list` 返回空数组、零上下文开销）在启动原生 Codex 时自动拉起浮层，Codex 退出 3 秒后自动退出。

## 快速开始

### 下载 Release 直接运行

1. 在 [GitHub Releases](https://github.com/JiuGe1024/Codex-InputUsage/releases/latest) 的 Assets 中下载 Windows x64 版 `Codex-InputUsage-Overlay.exe`。
2. 打开通过 Microsoft Store 安装的原生 Codex Desktop，双击下载的 EXE。切回 Codex 窗口，浮层会停靠在输入框工具栏。
3. 需要关闭时，在 Windows 系统托盘中右击 Codex InputUsage，选择「退出 Codex InputUsage」。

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

自检报告（13 组核心断言）与明暗双主题、150% DPI 各页签预览图输出至 `work/`（不干扰正在运行的浮层实例）。

## 隐私与安全

正常启动默认不记录常规诊断日志，也不截屏。浮层在本机处理用量和会话匹配数据。需要排查时，可传入 `--diag` 写入脱敏定位日志，或传入 `--diag-capture` 单独保存首次停靠区域截图。文件保存在 `%LOCALAPPDATA%\CodexInputUsage`。截图可能含屏幕上的会话信息。

## 目录结构

```text
src/overlay/                  # 伴随浮层全部 C# 源码（22 个模块）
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
