# Codex InputUsage

在 Windows 版 Codex Desktop 的输入框旁，随时看见**输出速度、Token 用量和缓存命中率**。鼠标停在数字上就能看最近 20 轮的走势，点开状态条可以查每一轮的耗时、费用和上下文变化。

**[下载 Windows x64 版](https://github.com/JiuGe1024/Codex-InputUsage/releases/latest/download/Codex-InputUsage-Overlay.exe)**　·　[更新说明](https://github.com/JiuGe1024/Codex-InputUsage/releases/latest)　·　[快速开始](#快速开始)　·　[随 Codex 启动](#随-codex-启动)　·　[常见问题](#常见问题)

![分别悬停在速度、Token 和缓存胶囊上的效果](docs/images/hover-light.png)

适用于 Microsoft Store 原生版 Codex Desktop。手动运行只需一个 EXE，数据在本机处理，无需开启 CDP。下方界面使用示例数据。

## 快速开始

1. 打开 Codex Desktop，进入任意对话。
2. 下载并双击运行 [Codex-InputUsage-Overlay.exe](https://github.com/JiuGe1024/Codex-InputUsage/releases/latest/download/Codex-InputUsage-Overlay.exe)，切回 Codex 窗口。
3. 在输入框旁悬停查看趋势，左键打开详情，右键选择常驻指标。需要关闭时，在系统托盘右击图标，选择「退出 Codex InputUsage」。

**从旧版升级**　先从托盘退出浮层，再替换原路径下的同名 EXE 并启动。已配置随 Codex 启动的用户，请同步更新仓库中的 `scripts/`，以启用 v1.2.0 的意外退出恢复功能。

## 看懂一轮对话

| 当前会话 | 调用明细 |
| :---: | :---: |
| ![会话累计费用、分代理上下文和额度卡](docs/images/agents-session-light-100.png) | ![展开主轮查看子代理与耗时瀑布图](docs/images/agents-turns-expanded-dark-100.png) |

- **这轮用了多少？** 「当前会话」并排显示最近一轮和会话累计的 Token 与美元金额。点选子代理，可以单独查看它的上下文。
- **时间花在哪儿了？** 在「调用明细」悬停或选中一轮，查看首字等待、模型事件、工具执行和子代理的时间线。同一行的重叠区间只计一次，不同行可能并行。空白处表示没有对应事件记录。
- **上下文为什么突然变短？** 进入「调用明细 → 总汇总 → 上下文」。橙色标记表示记录到压缩事件，悬停查看压缩前后的输入量。蓝色圆环标出相邻样本中增长最多的一轮。当前会话里的分类增减值为估算。
- **额度什么时候恢复？** 5 小时和每周额度卡分别展示余量、重置时间、周期 Token、缓存率和费用。若记录只有周额度，周卡占满一行，配额胶囊和低余量提醒也跟随周额度。余量取自额度记录，不能用 Token 总数直接换算。

## 更多用量视图

| 想看什么 | 在哪里看 |
| --- | --- |
| 最近 20 轮的变化 | 悬停在速度、Token 或缓存胶囊上。速度每轮一个点，跳过缺少有效速度的轮次，生成中只更新当前轮。配额胶囊只显示余量。 |
| 一次会话的走势 | 「调用明细 → 总汇总」可切换总 Token、上下文、TPS 和首字等待，并查看趋势拟合与模型构成。 |
| 哪些会话消耗最多 | 「用量统计 → 用量概览」选择日期范围，切换 Token 或费用，查看趋势、模型排行和会话 Top 5。 |
| 哪天最忙 | 「用量统计 → 热力图与日报」选择最近 90 天、半年或一年，按 Token、费用、轮数或活跃时长着色。悬停看当天数据，单击固定日报。 |

### 热力图与日报

日期按本机时区划分。Token 和费用按每次响应的时间归入当天。跨午夜的一轮对话，轮数和耗时都计入最后一次响应所在日。

日报包含子代理和自动审查。活跃时长按已完成轮次累计，扣除工具独占时间，并行代理的时段可能重叠。只有 SQLite 总量、缺少响应时间的记录会保留在概览中，因此逐日相加可能小于概览总量。

### API 等值费用

美元金额用于比较用量成本，实际订阅扣款以账单为准。程序按日志中的模型 ID 和[内置价格表](src/overlay/ApiCost.cs)折算历史文本 Token。价格表取自 2026-12-23 的 [OpenAI 标准短上下文价格](https://developers.openai.com/api/docs/pricing/)。日志中的模型名无法证明实际执行模型。

- 新输入、缓存读取和输出分别计价，推理已含在输出中。缓存节省表示相同 Token 全部按新输入计价时多出的费用。
- 金额仅包含可定价的部分，不含长上下文附加费、加速、缓存写入或额外工具费用。缺少模型或价格时仍统计 Token，用量页显示价格覆盖率。
- 费用排行只列出有可估算用量的会话，工作子代理归入主会话。

## 控制中心

| 上下文压缩前后 | 控制中心 |
| :---: | :---: |
| ![橙色压缩标记与最大增长圆环](docs/images/compression.png) | ![输入栏顺序、主题、提醒和价格设置](docs/images/controls-dark.png) |

点击状态条进入「控制中心」，选择常驻项。点击顺序栏中的项目可将它移到最前。本轮与累计共用一个 Token 胶囊。主题、强调色、字号、悬停延迟和淡入动画可分别调整。

控制中心底部可打开[项目主页](https://github.com/JiuGe1024/Codex-InputUsage)、[检查更新](https://github.com/JiuGe1024/Codex-InputUsage/releases)和[问题反馈](https://github.com/JiuGe1024/Codex-InputUsage/issues)。悬停在按钮上可查看完整网址，点击后由默认浏览器打开 GitHub，程序不会在后台检查或安装更新。

**低余量提醒**默认关闭。开启后按实际剩余百分比触发，运行期间 5 小时和周额度每个周期各提醒一次。

<details>
<summary>自定义模型单价与设置文件</summary>

设置保存在 `%LOCALAPPDATA%\CodexInputUsage\settings.json`。点击「编辑价格」打开同目录下的 `prices.json`，以模型原始 ID 为键，按美元／百万 Token 填写 `input`、`cache`、`output`，单价最多两位小数。

保存后点「重新加载」，历史记录会按新单价重算。未覆盖的模型沿用内置价格。格式错误时保留本次运行中上次生效的价格。

</details>

### Dot 伙伴

![工具调用时，白色 Dot 会在「钉住」左边举起小扳手](docs/images/dot-header.png)

「钉住」左边多了一只白色 Dot。开始生成和完成一轮时，它会跳一下，调用工具时会举起小扳手，上下文压缩时会把自己也压扁。点它一下，还会有小动作。

做出来纯图一乐，好像也不怎么能看到(

默认开启。可以在「控制中心 → Dot 伙伴」关闭，重启后会记住选择。

## 随 Codex 启动

需要 Node.js 和[完整仓库](https://github.com/JiuGe1024/Codex-InputUsage/archive/refs/heads/main.zip)。将下载的 EXE 放入仓库的 `outputs/` 目录，在仓库根目录打开 PowerShell，运行以下命令。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Install-AutoStart.ps1
```

安装脚本向 `~/.codex/config.toml` 注册一个不提供工具的 MCP 伴随进程。它随 Codex 拉起浮层，并在浮层意外退出后尝试恢复。手动从托盘退出会停止本次自动恢复。

可从右键菜单切换「跟随原生 Codex 自动启动」，或运行以下命令移除伴随入口并清理旧版注册表项。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Uninstall-AutoStart.ps1
```

## 常见问题

**切换对话后看不到状态条，怎么排查？**

先看系统托盘中的 InputUsage 图标。图标仍在时，检查当前窗口是否为 Dot 或 ChatGPT 工作模式，以及输入框工具栏是否有足够空间。切回 Codex 或扩大窗口后，程序会重新定位。恢复后可在「控制中心 → 运行诊断」查看最近 8 条状态变化，包括隐藏原因、匹配方式和定位耗时。

图标消失时，可在任务管理器确认 `Codex-InputUsage-Overlay.exe` 是否仍在运行。若进程已退出且没有配置伴随启动，重新双击 EXE 即可。最近四次启动时间和退出状态保存在 `%LOCALAPPDATA%\CodexInputUsage\launches.txt`。

**为什么有时显示 `--`？**

程序用 Windows UI Automation 定位输入框，通过本地 IPC 或会话标题、可见正文来匹配会话。无法唯一确定当前会话时，相关数值显示为 `--`。切到 Dot 或 ChatGPT 工作模式时，浮层隐藏并暂停匹配。

**会保存屏幕截图吗？**

正常运行不截屏，最近 8 条状态变化只保存在内存中。排查问题时可用 `--diag` 写入脱敏定位日志，或用 `--diag-capture` 保存首次停靠区域截图。诊断文件位于 `%LOCALAPPDATA%\CodexInputUsage`。截图可能含有对话内容，分享前请检查。

## 构建与自检

在仓库根目录运行以下命令。构建使用 Windows 自带的 .NET Framework 4.x `csc.exe`，无需额外 SDK 或 NuGet 依赖。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/Build-OverlayPrototype.ps1
.\outputs\Codex-InputUsage-Overlay.exe --self-test
```

自检报告和明暗主题、不同 DPI 的离屏预览保存在 `work/`。预览可能包含本机用量数据。

[浮层源码](src/overlay/) · [构建与启动脚本](scripts/) · [架构说明](STATE.md) · [迭代记录](TASKS.md) · [验证记录](VALIDATION.md)

## 致谢

感谢 [@yuhuan-dev](https://github.com/yuhuan-dev) 开源的 [Antigravity Usage & Speed Monitor](https://github.com/yuhuan-dev/antigravity-usage-monitor)。Codex InputUsage 主要参考了该项目的视觉设计，包括输入栏的指标胶囊、速度与缓存命中率的分级配色，以及上下文用量的分色展示。
