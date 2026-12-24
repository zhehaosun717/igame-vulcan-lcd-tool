# igame-vulcan-lcd-tool

Windows 上的七彩虹 iGame 火神 LCD 3.0 侧屏控制工具：C# / WinForms 宿主 + Vue 3 / TypeScript / WebView2 界面。1.0.7 安装版和便携版附带 LCD 厂商库及转换工具，无需另装 iGameCenter。源码开发环境仍可回退到本机安装的厂商库。

本目录为 GpuLcd 1.0.5 + DSH 插件 0.1.1 发布产物，包含 Codex、Claude Code、DeepSeek Harness 和 SignalRGB 联动修复。仅完成离线验证；不表示桌面已安装、生效或物理上屏。旧版本附件保持不变，不能视为已含本次修复。

## 下载

在本私有仓库的 [Releases](https://github.com/zhehaosun717/igame-vulcan-lcd-tool/releases/latest) 下载：

- `GpuLcd-Setup-1.0.7.exe`：每用户安装版。
- `GpuLcd-1.0.7-portable.zip`：完整解压后运行其中的 `GpuLcd/GpuLcd.exe`。
- `dsh-gpulcd-status-0.1.1.zip`：独立插件，包含运行库、manifest、bundle patch、说明、契约记录与许可证。
- `SHA256SUMS.txt`：上述三个最终文件的 SHA-256。

保留 `vendor/` 目录和 exe 旁的 WebView2 DLL。包内包括 LCD / NVAPI 库、SAVI / FFmpeg、私有 x86 VC90 CRT，以及助手钩子和灯效模板。仍需 Windows x64 / .NET Framework 和兼容的显卡 USB 连接；WebView2 Runtime 未捆绑，缺少时尝试回退经典界面。SignalRGB 联动需另装 SignalRGB。

第三方二进制仅放在私有 Release 附件中，不写入 Git 源码历史。见 [第三方组件说明](THIRD-PARTY-NOTICES.md)。

## 功能

- 屏幕开关、亮度、不透明度、方向、监控页轮播。
- 图片和动画转换、上传、播放与默认画面设置。
- 自定义文字、实时数据、进度条和限时通知。
- Codex / Claude Code / DeepSeek Harness 工作、等待、完成状态动画及各自灯光配色。
- SignalRGB 默认彩虹、状态灯效、时间偏移和速率校准。
- 同步到 Dot Matrix Studio 点阵屏：同色状态图标，夜间熄灯时一起熄灭；两个助手同时工作时，显示的那个至少保持 15 秒，不再来回跳。
- 一键关闭屏幕和灯光，恢复后继续原状态。
- 存储维护和开机动画工具。
- 新网页界面及经典 WinForms 备用界面（`--classic`）。

## 源码结构

- 根目录 `*.cs`：宿主、屏幕控制和联动；`WebUi.cs` 为网页界面桥接。
- `ui/`：Vue 3、Nuxt UI、Vite 前端，协议见 `ui/docs/bridge-protocol.md`。
- `integration/`：事件钩子、状态机、SignalRGB 灯效、辅助命令和测试。
- `tests/`：状态机、完成补收、进度通知测试。
- `installer/`、`package.ps1`：安装程序和便携包构建。
- `anims/cc*.gif`、`integration/anims/cx*.gif`：两种助手的状态动画。
- `docs/`：较早版本的技术笔记，部分条目已经过时，以当前实现为准。

## 构建

需要 Windows、Node.js/npm、Visual Studio 2022 Community 的 Roslyn 编译器，以及安装在 `C:\Program Files\iGameCenter` 的厂商 DLL 和转换工具。编译器和厂商路径配置在 `build.cmd`；若存在 `vendor/iGameCenter`，构建和运行均优先使用它。可从完整便携包取出该目录进行开发。

新界面还需要 WebView2 Runtime。在 `lib/` 准备 Microsoft.Web.WebView2 NuGet 包中的以下文件；本机验证版本为 **1.0.4258.31**：

- `lib/net462/Microsoft.Web.WebView2.Core.dll` → `lib/Microsoft.Web.WebView2.Core.dll`
- `lib/net462/Microsoft.Web.WebView2.WinForms.dll` → `lib/Microsoft.Web.WebView2.WinForms.dll`
- `runtimes/win-x64/native/WebView2Loader.dll` → `lib/WebView2Loader.dll`

```powershell
cd ui
npm run build
cd ..
.\build.cmd
```

前端产物会嵌入 `GpuLcd.exe`；程序所需的 WebView2 DLL 会复制到 exe 旁。`package.ps1` 可生成安装包和便携包。厂商 DLL、第三方二进制、安装包和编译产物不写入 Git 历史。`package.ps1` 从构建机收集厂商文件和 VC90 x86 CRT，将其放入发行包。

## 联动

保持工具运行，在联动页面启用对应客户端。将 `integration/CodexLCD.template.html` 作为本地 SignalRGB 灯效导入并选中。灯效通过本机事件接口接收状态，工具通过 SignalRGB 自带 MCP 读取确认。

`integration/Hook.cs` 编译为 `GpuLcdHook.exe`。参考 `integration/hooks.example.json` 配置 Claude Code；Codex 示例为 `integration/codex-hooks.example.json`；Antigravity（桌面版 / IDE / CLI 共用 `~/.gemini/config/hooks.json`）示例为 `integration/antigravity-hooks.example.json`。替换示例安装路径，并将事件项合并到已有配置，避免覆盖其他钩子。动画上传后分别命名为 `ccwork/ccask/ccdone.savi`、`cxwork/cxask/cxdone.savi`、`dswork/dsask/dsdone.savi` 和 `agwork/agask/agdone.savi`。

DeepSeek Harness：不是钩子，而是一个 DSH 插件（`dsh-plugin/` 目录，随安装包和便携包附带）。它把 DSH 的会话状态翻译成同一套事件写进事件管道，client 为 `dsh`，所以不用另配钩子。部署说明见 [插件 README](dsh-plugin/README.md)。**插件 0.1.1 必须配套 GpuLcd >=1.0.5**；原子 `state=waiting` 恢复不适用于旧 1.0.4。旧插件 0.1.0 有中间件截断工具链的缺陷，不再建议使用。仅实际离线验证 DSH **0.2.1-rc.2**；元数据下限收紧为 `>=0.2.1-rc.2`，不再宣称 `>=0.1.7` 普遍兼容，未来版本仍需重新验证契约。Node.js 运行与开发下限保持 **24**。屏上用 `dswork/dsask/dsdone.savi` 三张动画，配色是深蓝 / 紫 / 碧绿（见下方 12 色表）。包内附带 `anims/dswork.gif`、`dsask.gif`、`dsdone.gif`；SAVI 转换后的实际上传须在用户后续授权的受控阶段完成，本轮不上传。有了它，Claude Code、Codex、DeepSeek Harness 和 Antigravity 四边可以同时驱动同一块屏幕，谁在忙就显示谁。

三路（SignalRGB 灯效、Dot Matrix Studio 点阵屏、联动页说明）共用一套 12 色，每个品牌的每个状态都能分开：

| 品牌 | 工作中 | 等待确认 | 本轮完成 |
| --- | --- | --- | --- |
| Claude Code | `#E8622C` 橙 | `#FFD21F` 金黄 | `#5BD44A` 草绿 |
| Codex | `#00C8F0` 天青 | `#FF3DA8` 玫红 | `#C6F01E` 黄绿 |
| DeepSeek Harness | `#4D6BFE` 深蓝 | `#A24DFF` 紫 | `#10D9A0` 碧绿 |
| Antigravity | `#D946EF` 星云紫 | `#FF5252` 珊瑚红 | `#8ED0FF` 星光冰蓝 |

灯光节奏四家一致：工作缓慢流动（横扫光带用该品牌工作色），等待较快呼吸，完成约 1 秒渐亮后保持，不再闪烁。空闲彩虹、熄灯与唤醒不变。手动预览（SignalRGB 里的 Preview）没有来源，按 Codex 这组颜色显示。

颜色单源：以上 12 色和点阵屏空闲色（`idle`）的唯一来源是 `integration/palette.json`。改色只改这个 JSON，再运行 `python tools/build_palette.py` 同步生成三处：`integration/Palette.g.cs`（编译进 GpuLcd，供点阵屏用）、`integration/CodexLCD.template.html` 里的 `PALETTE`（SignalRGB 用）、`tools/palette_generated.py`（GIF 脚本用）。运行 `python tools/build_palette.py --check` 可检查生成物有没有被手改漂移。显卡屏 GIF 用 `python tools/make_brand_anims.py` 生成（内部会调根目录 `make_claude_anims.py`，两者颜色都来自生成色板）；旧的 `make_dsh_anims.py` 因配色过时已删除。`integration/test-effect.cjs` 与 `tests/DotMatrixTests.cs` 也都直接对照 `palette.json` 校验，不写死色值。

点阵屏：联动页勾选「同步到 Dot Matrix Studio 点阵屏」（默认开）。GpuLcd 只是点阵屏的一个任务状态订阅源，点阵屏本身是独立作品，本地操作优先：

- 发送规则：只在状态或熄灯变化时 POST 到 `/api/scene?source=hook`，平时每 60 秒一次保活，读取 `agent-api.json` 发现 pid/token 变化（Dot Matrix Studio 重启）后 5 秒内补发。不再每 15 秒 GET 核对，也不盲重试。
- 夜间熄灯：发显式 `{"kind":"off"}`。若连的是尚未升级的旧版 Dot Matrix Studio（返回 HTTP 400），自动回退发旧的空像素帧，因此 GpuLcd 可以先单独升级。
- 本地优先：你在 Dot Matrix Studio 里投屏、存 GIF、清屏、显示硬件时钟或关闭「Agent 显示」时，外部推送只更新内存里的最新场景，绝不抢屏；你切回「Agent 显示」时立即显示最新任务状态（包括熄灯）。
- 颜色一致：所有状态（包括 `idle`）都显式带 `palette.json` 的 `color`，不再使用 DMS 兜底色。
- MCP 边界：新版 Dot Matrix Studio 已移除向物理屏直推画面的 MCP 工具（`set_status`、`set_mood`、`show_text`、`draw_pixels`），AI 在编辑器里画作品仍可用 `editor_draw`。不要再把 Dot Matrix Studio 自带的 hook CLI 挂进助手生命周期 hook，任务状态统一由 GpuLcd 推送。
- 回滚开关：如需临时恢复旧的「每 15 秒 GET 核对 + 2 秒重试」逻辑，在 `%APPDATA%\GpuLcdTool\integration.json` 里把 `"DotMatrixLegacyMode"` 设为 `true`（改回 `false` 或删掉该项即恢复新逻辑，不用重装）。

只走 127.0.0.1，不碰显卡屏串口。

## 1.0.5 修复与验证范围

- 插件中间件继续执行并原样返回 `next()`，保留下游拒绝/异常；完成提示只来自观察过有效步骤的成功 `turn/end`，不把 idle、取消、失败或空唤醒当成功。
- 完整 OK 换行才计 ACK；单在途 FIFO、有界队列和 5 秒排队过期。未确认的启动按 15 秒心跳有界恢复；所有排队活跃事件在真正写入时读取当前状态，旧轮次不复活，等待原子恢复不先降级为工作。ACK 只证明接收/排队，不证明 UI 已应用或硬件已显示。
- SignalRGB 增加 `dsh@working/waiting/done` 配色和 `client=dsh` 回执；同状态换来源也刷新。联动 UI 修复部分设置保存后的本地基线，显式 false/0 不丢失。
- 未知来源不再静默归入 Codex；关闭来源清除旧状态。等待 > 工作 > 完成的优先级与同级来源至少 15 秒保持不变。Dot Matrix 协议已离线验证，本次不升级或打包 dot-motion-builder。

## 验证

```powershell
npm --prefix ui run build
node integration/test-effect.cjs
```

`tests/` 下的 C# 单元测试需与对应状态机 / 完成读取 / 显示任务源码一起编译。`integration/run-webbridge-test.ps1` 是实机测试，会连接设备并要求托盘程序退出；日常源码检查不必运行它。该脚本依赖本机备份，不适用于直接在新机器运行。

`python tools/verify-package.py` 在临时目录验证逐文件清单、版本、真实内嵌 UI 与新构建 dist、三份插件逐字节一致性、三条 SHA256SUMS、包内库加载、安装器 payload 与便携包一致性，以及独立 GIF→SAVI 转换。系统 python 不可用时请用现成可用的 Python 解释器，不要运行商店安装别名。不会运行安装器或向屏幕写入指令。

## 数据与运行限制

个人配置保存在 `%APPDATA%\GpuLcdTool`，不随仓库上传。运行日志、设备枚举、布局快照、固件转储、备份、依赖目录和构建输出均排除。

上传期间由宿主控制写入互斥；维护功能可能切换 USB 模式。不要同时运行多个控制屏幕的程序。界面确认框和现有硬件限制仍适用。此工具只在特定硬件环境中验证，不承诺支持所有火神型号。

## 连不上屏幕

日志（`%APPDATA%\GpuLcdTool\log.txt`）里出现「写入超时」和「找到显卡和 LCD，但屏幕串口握手失败」，多半是串口号冲突：屏幕是设备管理器「端口 (COM 和 LPT)」里的「USB 串行设备」（USB ID 0C45:9830），如果「蓝牙链接上的标准串行」占了同一个 COM 号，打开的其实是蓝牙端口。把蓝牙那个端口的 COM 号改掉（属性 → 端口设置 → 高级），再禁用并启用一次 USB 串行设备或重启即可；不用蓝牙串口的话，也可以在「更多蓝牙设置 → COM 端口」里删掉它们。
