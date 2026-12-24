# GpuLcd 1.0.9

本版把 GpuLcd 与 Dot Matrix Studio 点阵屏的联动从「两边互相轮询纠正」改为「GpuLcd 作为任务状态订阅源」，并把品牌颜色表收敛成单一来源。显卡屏、SignalRGB 灯效和 DSH 插件（仍为 0.1.2）逻辑不变。

## 主要变化

- **点阵屏订阅源推送**：GpuLcd 只在状态或熄灯变化时向 Dot Matrix Studio POST 场景，平时每 60 秒一次保活；每 5 秒读取本地 `agent-api.json` 检测 Dot Matrix Studio 重启（pid/token/port 变化）后 5 秒内补发。不再每 15 秒 GET 轮询，也不因他方画面重发抢屏。
- **本地操作优先**：搭配新版 Dot Matrix Studio（推荐 0.3.2）时，你投屏、存 GIF、清屏、显示硬件时钟或关闭「Agent 显示」时 GpuLcd 不抢屏，切回「Agent 显示」立即显示最新任务状态。
- **显式熄灯与旧版兼容**：夜间熄灯发送 `{"kind":"off"}`。若连接到尚未升级的旧版 Dot Matrix Studio（返回 HTTP 400），自动改用旧的空像素帧重发，因此 GpuLcd 1.0.9 可以先单独升级。
- **颜色单源 `integration/palette.json`**：4 个品牌的工作/等待/完成 12 色与点阵屏空闲色（`#5AA0FF`）统一由 `integration/palette.json` 管理，构建时同步生成 C#、SignalRGB 模板 `PALETTE` 与 GIF 脚本色板。所有 12 色数值保持不变，随包 GIF 不变。新增 `tools/build_palette.py --check` 防漂移检查。
- **回滚开关**：如需临时恢复旧的点阵屏发送逻辑（每 15 秒 GET 核对、2 秒重试），在 `%APPDATA%\GpuLcdTool\integration.json` 中把 `DotMatrixLegacyMode` 设为 `true` 即可，改回 `false` 或删除该项恢复新逻辑。

## 使用与升级提示

- 推荐与 Dot Matrix Studio 0.3.2 搭配：新版 Dot Matrix Studio 移除了向物理屏直推画面的 MCP 工具，任务状态只由 GpuLcd 推送，熄灯也不再被心情保持挡住。请安装后启动一次 Dot Matrix Studio 并重启 Claude Code / Codex 中的 MCP 会话。
- Claude Code 和 Codex 的 hook 配置请指向安装目录里的 `integration\GpuLcdHook.exe`（如果以前手工指向过其他源码目录下的旧副本，请改成安装目录路径）。DSH 仍通过随附插件 `dsh-gpulcd-status` 0.1.2 接入。

## 离线验证

- `tests/run-dotmatrix-offline.ps1`（色板生成一致性检查、点阵屏场景/调度/HTTP 回退测试、SignalRGB 灯效脚本测试）通过。
- `tools/verify-package.py` 已对安装包、便携包和插件包做离线核验，SHA-256 见 `SHA256SUMS.txt`。