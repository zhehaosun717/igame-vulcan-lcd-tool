# 小屏幕与助手 / SignalRGB 联动

已安装 Codex 和 助手 B 状态钩子、CodexLCD 本地灯效。
配置备份位于 %APPDATA%/GpuLcdTool/integration-backups/20261007-001205。

## 使用

保持小工具在托盘运行。“联动”页分别开关 Codex、助手 B 和 SignalRGB。
SignalRGB 选中免费本地灯效 CodexLCD；“打开 SignalRGB 灯效库”按钮可打开选择页面。
三家各用一组颜色（1.0.8 扩为四家 12 色表）。Codex、DeepSeek Harness 和 Antigravity 结束提示 30 秒，Claude Code 保留 120 秒。
结束后恢复默认动画；多个任务并行时等待操作优先，然后工作，最后结束提示。
“本轮结束”不代表任务成功。30 分钟没有事件的状态自动过期。

## 来源协议（DSH / Antigravity）

GpuLcd 汇总 Codex、Claude Code、DeepSeek Harness 和 Antigravity 的会话状态，再统一转发给 LCD、SignalRGB 和 Dot Matrix Studio。DSH 插件不要同时直发第二路点阵画面，以免绕过汇总优先级并抢屏。Antigravity、Antigravity IDE 与 Antigravity CLI 共用 `~/.gemini/config/hooks.json`；`PreInvocation`、`PostToolUse` 与 `Stop` 分别映射到工作中、结束（`USER_CANCELED` 立即清空回空闲），`ask_question` 及需要 `RequestFeedback` 审阅的计划文件写入映射为等待确认，系统级命令授权弹窗暂不可由自定义钩子感知。

| 来源 | 工作 / 等待 / 结束事件 | 12 色配色 | 结束提示时长 |
| --- | --- | --- | --- |
| Codex | `working` / `waiting` / `done`（保留裸事件） | 天青 `#00C8F0` / 玫红 `#FF3DA8` / 黄绿 `#C6F01E` | 30 秒 |
| Claude Code | `claude@working` / `claude@waiting` / `claude@done` | 橙 `#E8622C` / 金黄 `#FFD21F` / 草绿 `#5BD44A` | 120 秒 |
| DeepSeek Harness | `dsh@working` / `dsh@waiting` / `dsh@done` | 深蓝 `#4D6BFE` / 紫 `#A24DFF` / 碧绿 `#10D9A0` | 30 秒 |
| Antigravity | `antigravity@working` / `antigravity@waiting` / `antigravity@done` | 星云紫 `#D946EF` / 珊瑚红 `#FF5252` / 星光冰蓝 `#8ED0FF` | 30 秒 |

1.0.8 起 SignalRGB 灯效与 Dot Matrix Studio 点阵屏共用上述 12 色（模板 `PALETTE`、`DotMatrixScene.cs` 两处常量）。节奏四家一致：工作缓慢流动（2.52 秒一周，亮度 50%–100%，横扫光带用该品牌工作色），等待较快呼吸（1.92 秒一周，35%–100%），完成从 55% 用 1 秒渐亮到满亮后保持，不再闪烁。手动预览没有来源，按 Codex 这组颜色显示。下文旧版本记录里的颜色是当时的历史配色。

灯效接受原文及 URL 编码事件，发送者仍必须为 `GpuLcdTool`。非空闲状态按来源配色；同状态切换来源也会生效，同来源的结束心跳不重启动画。`idle`、`idle@epoch@offset[@percent]`、`sleep` 和 `wake` 协议不变，熄灯始终优先于任务和手动预览。

回执保留 `GpuLcdState=状态;seq=序号` 旧格式；Claude / DSH / Antigravity 追加 `;client=claude`、`;client=dsh` 或 `;client=antigravity`。GpuLcd 连同来源一起去重并显示确认来源；不带来源的旧回执仍表示 Codex。

DSH 事件的 `UserPromptSubmit` 可带 `state: "waiting"`，一次替换旧轮次并直接进入等待，供插件恢复丢失的启动事件；不必先发 working 再发等待。`state` 省略、空值（含 null）或 `"working"` 沿用工作启动，其他非空值拒绝该次 DSH 启动。此扩展仅对 `client: "dsh"` 的启动事件有效，其他客户端和非启动事件忽略它；原有非启动事件的轮次与关闭检查不变；显示优先级见下方「1.0.7 显示规则」。

事件入口只接收精确小写的 `codex`、`claude`、`dsh`、`antigravity`。未知来源、大小写变体、空字符串和显式 null 均不落入 Codex；旧事件省略 `client` 字段时仍使用默认 Codex。关闭某客户端会清除其已合并状态，重新开启只接收新事件，不恢复旧任务。显示优先级见下方「1.0.7 显示规则」。

此修复仅通过离线状态机、脚本渲染和设置合并测试验证，未连接真实灯光或屏幕。部署仍需另行安装新版 GpuLcd、更新 SignalRGB 本地模板，并在用户许可下验证真实事件与设备输出；本次不修改真实 DSH profile、不重启应用、不上传屏幕。

## 1.0.7 显示规则与熄灯修复

显卡屏、SignalRGB 和点阵屏共用 `LinkState.Current()` / `CurrentClient` 的同一个结果，不再各自判断。

- 优先级：等待（立即抢占）> 10 秒内刚完成的一轮 > 工作 > 较旧的完成（Codex / DSH 30 秒、Claude 120 秒回退窗口不变）。完成不会再被别的会话的工作盖住；同一会话发起新一轮（UserPromptSubmit）时立即结束它的完成展示。
- 工作中固定显示「本轮开始最早」的会话（每个会话条目记录本轮开始时间；Claude 的 turn_id 为空，按 UserPromptSubmit 时刻计），直到它 Stop / SessionEnd / Interrupt / 30 分钟过期才换下一个；工具事件不再导致约 15 秒一次的来回切换。等待结束或 10 秒完成展示结束后回到这个固定会话。两个来源同时等待时仍保留 15 秒来源保持。
- 显卡屏：联动播放不再挂 30 分钟恢复定时器。恢复定时器（只由管道 `flash 文件 秒数` 设置）触发时，若联动非空闲则把屏幕交还当前联动动画；若屏幕被任何途径恢复成默认动画而联动仍非空闲，下一个 tick 重发联动动画并记日志「联动重发」。外部 `play` 显式播放的其他文件不被抢回。
- 熄灯：灯效新增持久属性 `nightMode`（boolean，默认 0）。GpuLcd 切换熄灯时经 SignalRGB MCP 的 `effect_setproperties`（参数为扁平对象 `{"nightMode": true}`）写入，读回 `read_effectsettings` 确认；只写这一个属性。灯效每次加载的第一帧就读该属性，重载后保持全黑；不再依赖未持久化的 localStorage。sleep / wake 事件协议不变，重复 sleep 不再刷日志。
- 兜底：熄灯期间 sleep 每 2 秒重发；灯效每次加载打印一次 `GpuLcdBoot=毫秒;night=0|1`，GpuLcd 在熄灯中读到新的启动标记就立即重发 sleep。日志会记录「熄灯中检测到灯效重新加载」「灯效重载后已重发 sleep」和属性写入结果，便于复查。熄灯期间及切换后约 2 分钟内，即使未开启 SignalRGB 同步也会运行 MCP 读取与属性写入。
- 旧模板（无 `nightMode` 属性）照旧只靠 sleep 心跳；需要把新的 `CodexLCD.template.html` 重新导入 SignalRGB 才有持久熄灯。

验证：离线状态机测试（含 2 小时逐秒的屏幕错位模拟及 1.0.6 规则的反向对照）、灯效脚本渲染测试（含 20 次重载零亮帧）、完整宿主在临时目录编译通过。未连接真实屏幕、未调用写入类 MCP 工具、未重启 SignalRGB 或 GpuLcd；实际效果需新版部署后观察。

## 双向连接

小工具通过 SignalRGB 官方 16034 事件接口发送状态，灯效脚本打印带序号的接收确认。
小工具通过 SignalRGB MCP 的只读接口读取当前灯效、设置和确认日志。
SignalRGB 中 Preview / LCD test 的 Working / Waiting / Done / Idle 可反向触发屏幕预览，持续 8 秒。
Auto 表示跟随事件。当前预览选项要改变一次才会再次触发。
这是一组状态的联动，不是将任意 SignalRGB 灯效逐帧投屏。

不再使用原计划的 19347 本机 HTTP 回传口：SignalRGB 灯效网页禁止访问不安全 HTTP，故改用 MCP 读取。
没有改动浏览器安全设置，也没有绕过 Pro 限制。MCP 自动应用灯效要求 Pro，因此通过正常界面选择本地灯效。
助手消息正文、提示词和工具参数不记录、不转发；钩子仅转发事件类型、会话和回合标识。
不改变原 Codex notify，不修改 Codex 信任记录。若 Codex 提示审阅，可在 /hooks 查看这份钩子。

## 进度与通知

### 助手 B 独立状态灯效（2026-10-08）

小屏幕原本已按客户端播放 abwork/abask/abdone，但旧版灯光事件只发送 working/waiting/done，导致两种客户端同色。现在 助手B 的非空闲事件发送 asst@working、asst@waiting、asst@done，灯效解码并保留来源；同状态切换客户端也会更新。Codex 继续兼容原有事件，空闲彩虹和熄灯协议不变。

配色来自 anims/cc*.gif 和 make_asst_anims.py：工作 RGB(217,119,87) 陶橙，暖色流光轻呼吸；等待 RGB(240,180,60) 琥珀，约 1.92 秒呼吸；完成 RGB(120,200,120) 草绿，约 1 秒渐亮后保持。参考动画风格，不承诺物理逐帧同步。完成心跳不会反复触发渐亮，Codex 的翠绿呼吸保持原样。助手B 完成显示时间仍为 120 秒。

验证：JavaScript 渲染测试覆盖来源切换、三个配色、暖色流光、完成心跳、错误事件和熄灯优先级。test-asst-colors-live.py 经真实 助手B 钩子入口，实机核对三个 cc*.savi 播放状态及 asst@事件，并从运行中的 SignalRGB 日志确认三种状态已接收。测试会话已清理。

新增“进度 / 通知”页和 GpuLcdSend.exe。使用方法与脚本例子见 WIDGETS.md。
原生文字只支持英文、数字和 ASCII 符号；限时通知到期恢复原画面或最新助手状态。

## 关闭与恢复

### 一键睡眠熄灯（2026-10-07）

“基本”页顶部和托盘菜单均有“一键关闭灯光和屏幕”；开启后按钮变为“恢复灯光和屏幕”。屏幕亮度设为 0，SignalRGB 的 CodexLCD 灯效输出全黑。再次点击恢复原屏幕亮度及当前联动状态，空闲时回到默认动画。仅覆盖由当前 SignalRGB 灯效控制的灯具；需继续使用 CodexLCD 灯效。

熄灯状态独立保存于 integration.json，不覆盖 settings.json 中的亮度、默认动画等设置。任务、预览、通知和完成事件不会解除熄灯；重开小工具仍保持熄灯。灯效在可用时通过 localStorage 保留状态，小工具也会定期补发。关闭窗口可以留在托盘，恢复开关始终可用。

LCD 设置先使用厂家接口，再读回实际亮度；若不匹配，经已有 USB 串口重发厂家生成的同一设置包，并再次验证。不切换存储模式、不刷固件。可通过 GpuLcdTool 管道发送 night on、night off、night-status；重复 on/off 会重试硬件操作。

验证：实机亮度 0 → 9 → 0；通知及退出重开后仍为 0，正常设置文件哈希未改变。SignalRGB 日志确认 sleep/wake 已到达；灯效测试覆盖任务变化、手动预览、超时、重新加载和显式恢复。页面渲染检查确认八个原页签保留。

关闭各项开关即可停用相应联动；退出小工具用托盘菜单。
SignalRGB 重新选 Cobalt 可以回到此前灯效。
钩子安装前已备份；恢复时保留此后新增的其他配置。
无需删除屏幕上的 cx*.savi 或 cc*.savi，平时只切换播放，不重复上传。

## 依据

https://learn.chatgpt.com/docs/hooks
https://docs.signalrgb.com/developer/lightscripts/creating-dev-integrations/

## 完成状态补收（2026-10-07）

追加修正：一次真实任务完成后仍显示 working，日志显示主会话完成已补收，另一个无 transcript_path、无 Stop 的会话仍在状态机中。现在 Codex 新会话必须有受支持的本地会话记录路径才参与联动；已登记会话后续缺少路径的 Stop 等事件仍接收。未登记且无法跟踪结束的会话只记录诊断，不作为 working。助手 B 接收方式不变。此范围限制意味着没有本地记录路径的独立 Codex 会话暂不参与显示，不能把缺少结束证据当成持续工作。

验证：25 项完成补收断言、22 项状态机断言通过。test-untracked-live.py 在受控重启后注入可跟踪任务和无记录路径任务，通过前者的实际测试记录完成事件，确认运行程序从 cxwork.savi 切到 cxdone.savi；测试文件及会话已清理。启动后需等待 SignalRGB 既有手动预览结束，再做此项独占实机测试。

Codex 的 Stop 钩子之外，小工具还会跟踪本地钩子提供的会话记录路径，增量核对 event_msg 中的 task_complete / turn_aborted。只结束已登记且会话、轮次完全匹配的任务；旧记录不会结束新轮次，重复完成不会延长 Done。只在后台读取受支持的本地 sessions 路径，不记录对话正文。助手 B 继续使用现有钩子。

诊断：GpuLcdSend.exe links 可查看各会话状态；应用数据目录的 hook-events.jsonl 记录事件类型、会话、轮次和记录路径（约 1 MB 后轮换）。Stop 钩子返回空 JSON，符合协议。

验证：21 项原状态机断言、17 项完成补收断言通过；运行中的小工具在故意省略 Stop 的情况下，通过同轮完成记录关闭测试任务，同时保留其他工作任务。当前会话真实结束后的显示仍需在回复结束后观察。
## 默认动画与灯效时间对齐（2026-10-07）

速度校准：联动页增加“灯效播放速度（%）”，默认 100.00%，范围 95–105%，步长 0.01%。起始偏移只修正固定延迟；若对齐后逐渐偏离，可降低速度修正灯光领先、提高速度修正灯光落后。改速后重新播放并对齐，再观察多个循环。IdleRatePercent 独立保存，原偏移保留；未测量前不自动改变速度。新版事件为 idle@epoch@offset@percent，灯效仍兼容旧三段事件。相位计算为 elapsed×rate+offset，20 秒心跳不重置进度。

例：原速下 300 秒积累 0.3 秒领先，可先试 99.90%；同幅落后可先试 100.10%。这是基于匀速漂移的近似，若偏差忽前忽后或随机跳变，不应持续用调速追赶。当前未能读取屏幕实际播放帧，SAVI 标称时长不能证明硬件循环正好等长。模拟十分钟漂移、偏移独立性、心跳、旧协议及界面渲染检查通过；实物速度修正需测量。

默认 img1.savi 的本地上传副本头部为 554 帧、60 fps，循环 9233.333 毫秒。灯效配色已从该 SAVI 的 183 个独立 JPEG 画面提取，按帧索引播放，不再用原始 GIF 的 9250 毫秒周期。画面翻转按转换器的 hflip/vflip 还原后取左右区域配色。

小工具成功发送默认动画播放指令后记录系统时间，通过 idle@播放时间戳@偏移毫秒 事件传给 SignalRGB。灯效使用同一时间基准，即使事件晚到或灯效重载，也会追到对应相位。SignalRGB 当前会原样转交 URL 编码的事件文字，脚本先解码再校验。工作、等待、完成灯效保持原样。

联动页增加“默认灯效时间偏移（毫秒）”：正数让灯光提前，负数让灯光延后，每步 50 毫秒。点击“重播默认动画并对齐”可预览 30 秒，然后恢复助手状态。设备执行播放指令的实际时刻、LCD 的播放速率和 LED 输出延迟无法从现有厂商接口读取，故共享指令时间并不保证物理逐帧同步；需要观察实物校准。若换了默认动画，需重新提取配色与周期。

验证：SAVI JPEG 画面实际解码成功；脚本的延迟传递、循环边界、偏移和 URL 编码测试通过；实机 SignalRGB 日志出现 GpuLcdSync=时间戳;offset=0。物理同步效果等待用户确认。
### 配色修正：保留白色、黑色和空间分布
用户确认主要问题为“切换时间接近，但灯光颜色不像画面”。旧方案排除低饱和度/暗色像素、只选左右两种显著颜色，导致白底消失、黑底被小块彩色覆盖。现已改为 SAVI 每帧缩小到 16×4，共 64 个区域的面积平均 RGB，不排除白色与黑色，再映射到 SignalRGB 画布。保留原来的播放时钟、偏移和亮度系数。灯具在 SignalRGB 布局中的位置决定采样的画面区域，不是每个设备都显示全屏平均色。
脚本时序、状态、64 区域、白色及暗部保留测试通过；软件结果不替代物理灯具颜色的用户确认。

### 当前默认动画：彩虹猫 / img2.savi（2026-10-07）

当前屏幕设为 img2.savi：54 帧、60 fps、900 毫秒，18 个独立画面。整段众数 RGB 都是 [0,50,113]，直接套用上一张的每帧主色只会常亮深蓝。现采用六色平滑流动，约 5.4 秒一圈，不要求与 0.9 秒动作逐帧匹配。尾迹各色从 18 帧左侧彩带采样，结果为 [255,20,0]、[255,151,0]、[255,239,0]、[10,238,0]、[0,150,255]、[101,63,255]，记录于 nyan-palette.json；画布按位置呈现平滑过渡的彩虹。继承原默认亮度系数、15% 饱和度增强，以及完成状态翠绿呼吸和熄灯锁。

已备份上一张灯效至 backups/nyan-effect-20261007-145640。颜色、空间覆盖、循环接缝、状态及熄灯测试通过，SignalRGB 当前效果描述确认新版本载入。img2-contact.png 为完整循环的抽帧检查图。

### 上一张动画：6.gif / img3.savi（2026-10-07）

当前覆盖设置：按用户要求，6.gif 暂停分区取色，改用每帧出现次数最多的精确 RGB 值填满灯效画布，不排除白色或黑色。数据保存于 idle-dominant-palette.json，仍按 img3.savi 的 180 段帧序和 9000 毫秒周期播放。原 16×4 配色保留在 idle-spatial-palette.json，便于恢复。全部主色帧的全画布渲染、循环、任务状态、Done 呼吸和熄灯测试通过。

用户切换默认动画后已更新灯效配色。原图为 Pictures/gpu/6.gif，800×216、180 帧、9000 毫秒；实际上传副本 img3.savi 为 540 帧、60 fps、9000 毫秒，含 180 个独立 JPEG。按每个 JPEG 旋转 180 度还原上传方向，再用 BOX 面积平均缩至 16×4；保留全部 180 段时间戳及 RGB，写入 idle-spatial-palette.json 和 CodexLCD 灯效。img3-contact.png 是覆盖整段循环的 24 帧检查图。此前 img1 配色及安装版本保存在 backups/idle-img3-20261007-091454。

灯效已安装并经 SignalRGB 当前灯效描述确认载入；idle-sync 同时重播 img3.savi，日志确认共享时间戳。循环、配色数据、任务状态、Done 呼吸以及熄灯测试通过。仍需以实物观察判断时间偏移；换图片后不会自动重新提取配色。
