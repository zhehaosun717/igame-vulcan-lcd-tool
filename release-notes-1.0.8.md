# GpuLcd 1.0.8

接入 Antigravity（桌面应用、Antigravity IDE、Antigravity CLI）任务状态联动，统一扩展到显卡屏、SignalRGB 灯光和 Dot Matrix Studio 点阵屏三路输出，DSH 插件仍为 0.1.2。

## 新增功能

- **Antigravity 全局钩子联动**：`GpuLcdHook.exe` 新增 `antigravity` 客户端模式，适配 `~/.gemini/config/hooks.json` 的 `PreInvocation`、`PreToolUse`、`PostToolUse` 与 `Stop` 事件。正常完成保留 **30 秒**提示，用户主动取消（`USER_CANCELED`）立即清空回到默认动画。`ask_question` 及需要 `RequestFeedback` 审阅的计划写入触发等待确认状态（系统级命令授权弹窗暂不可由自定义钩子捕获）。
- **棱彩四芒星状态动画**：新增 **8 切面棱彩渐变四芒星**动画 `agwork.gif`、`agask.gif`、`agdone.gif`（完成主色为星光冰蓝 `#8ED0FF`），对应上传文件名 `agwork.savi`、`agask.savi`、`agdone.savi`。
- **联动开关与多客户端测试预览**：托盘主界面与新版设置页均新增「接收 Antigravity 任务事件」开关；「重播与测试」新增 **预览客户端** 下拉菜单，支持切换预览四家助手各自的显卡屏动画与 SignalRGB / 点阵屏配色。

## 12 色统一配色

显卡屏、SignalRGB 灯光与点阵屏扩展为 12 色表：

| 品牌 | 工作中 | 等待确认 | 本轮完成 |
| --- | --- | --- | --- |
| Claude Code | `#E8622C` 橙 | `#FFD21F` 金黄 | `#5BD44A` 草绿 |
| Codex | `#00C8F0` 天青 | `#FF3DA8` 玫红 | `#C6F01E` 黄绿 |
| DeepSeek Harness | `#4D6BFE` 深蓝 | `#A24DFF` 紫 | `#10D9A0` 碧绿 |
| Antigravity | `#D946EF` 星云紫 | `#FF5252` 珊瑚红 | `#8ED0FF` 星光冰蓝 |

## 升级说明

- 安装后需将新版 `integration/CodexLCD.template.html` 重新复制到 SignalRGB 本地灯效目录，并在 `~/.gemini/config/hooks.json` 合并 `integration/antigravity-hooks.example.json`（保留已有配置）。
- 需向显卡屏上传 `agwork.savi`、`agask.savi`、`agdone.savi`。
