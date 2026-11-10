# 实机自动化 E2E（零焦点 · 零系统输入）

这个目录是**开发期验证工具**，不随补丁发布，也不参与构建。

它解决的问题：补丁的功能只能在游戏里验证，但自动化测试不能抢用户焦点、不能把键盘鼠标从用户手里抢走、也不能真的让读屏软件念出台词。所以这里换了一个思路——**把所有「输入」和「输出」都留在游戏进程内部**：

| 方向 | 传统做法（已废弃） | 现在做法 |
| --- | --- | --- |
| 按键 | `PostMessage` / `keybd_event` / `SendInput` 发给窗口，必要时 `SetForegroundWindow` | 在游戏进程内用 Harmony 替换 `UnityEngine.Input` 的读取（`GetKey` / `GetKeyDown` / `anyKeyDown`），补丁以为有键被按下 |
| 推进剧情 | 发空格/回车给 Naninovel | 直接调用 Naninovel 的 `IInputSampler("Continue").Activate()` |
| 听播报 | 听真实语音（会出声），或截屏 OCR | `nvdaControllerClient.dll` 换成「静音语音捕获桩」，只把文本写进日志 |
| 看结果 | 人工看画面 | 读桩日志 + 驱动插件写的 `result.json` |

整个脚本里**没有** `SetForegroundWindow`、`SendInput`、`keybd_event`、`PostMessage`、`AttachThreadInput`。游戏用 `-screen-fullscreen 0` + `SW_SHOWNOACTIVATE` 启动，并运行在脚本用 `CreateDesktopW` 新建的**独立 Windows 桌面上**：窗口只出现在那个桌面里，用户的桌面看不到、也不会被激活。脚本启动前后都会对比前台窗口句柄，抢到焦点就立即报错。

## 文件

| 文件 | 作用 |
| --- | --- |
| `run_e2e.ps1` | 一键跑完：备份 → 编译语音桩/补丁/驱动 → 部署 → 启动 → 等驱动跑完 → 收集证据 → 按 SHA256 还原 → 写 `summary.md` |
| `driver/` | 进程内驱动插件（BepInEx 插件，仅测试用）：`E2ePlugin.cs` 装 Harmony 补丁；`Driver.cs` 是里程碑状态机；`Mod.cs` 反射读补丁内部状态并调 Naninovel；`SopA11yE2E.csproj` |
| `build_driver.ps1` | 单独编译驱动插件 |
| `nvda_stub.c` / `build_stub.ps1` / `stub_selftest.c` | 静音语音捕获桩：导出与 `nvdaControllerClient.dll` 同名的 7 个函数，`speakText` 等只写日志；`stub_selftest.exe` 是不启动游戏的离线单测 |
| `AudioMute.cs` | 只静音「本游戏」的音频会话（不影响系统其它声音），避免 BGM 打扰 |

## 用法

```powershell
# 完整跑一遍（默认 15 分钟内结束，剧情阶段最多 7 分钟）
pwsh -NoProfile -File tools\e2e\run_e2e.ps1

# 少一点干扰：跳过 F9 后端切换、不静音
pwsh -NoProfile -File tools\e2e\run_e2e.ps1              # 全流程（F9 默认不测）
pwsh -NoProfile -File tools\e2e\run_e2e.ps1 -NoMute      # 同时关掉游戏音频静音
pwsh -NoProfile -File tools\e2e\run_e2e.ps1 -TestBackend # 额外测 F9；本机若装了争渡/NVDA 等读屏，会真的切过去并可能发声

# 只做准备（部署桩/补丁/驱动并改配置），不启动游戏
pwsh -NoProfile -File tools\e2e\run_e2e.ps1 -Mode prepare

# 还原（用上次的运行目录）
pwsh -NoProfile -File tools\e2e\run_e2e.ps1 -Mode restore -RunDir D:\DSHWorkSpace\work\e2e-runs\20261110-190000
```

产物全部在 `-RunDir`（默认 `D:\DSHWorkSpace\work\e2e-runs\<时间戳>`）：

- `drive.log`：编排日志（含「启动前后前台是否变化」「逐文件还原校验」）
- `result.json`：驱动报告的里程碑
- `artifacts\speech.log`：桩捕获到的全部播报文本（**含剧透台词，不要提交到仓库**）
- `artifacts\LogOutput.log`、`artifacts\Player.log`：游戏侧日志
- `summary.md`：给人看的一页结论

## 它验证什么

驱动按顺序推进，并把每一步记成里程碑：

1. `startup_hint`：启动 6 秒后播报「无障碍补丁已加载…」
2. `backend_f9`（可选）：按 F9 循环语音后端且不写坏配置
3. `nav_enter`：合成导航开关键 `Ctrl+Alt+Shift+R` 进入菜单导航
4. `nav_items`：导航项被朗读（`导航模式…N / M`）
5. `quit_confirm`：在退出项按回车，播报「这是退出游戏…」
6. `quit_cancel_ok`：按任意其它键取消确认，再按回车只是重新播报确认
7. `start_game`：找到「开始」并激活
8. `story_lines`：剧情推进，台词被朗读（至少 5 句）
9. `repeat`：按退格重读上一句
10. `choice`：选项出现后按数字键选中
11. `hotspot_prompt` / `hotspot`：场景热点播报与数字键失败提示（探针反射构造 `WaitClick` 直接调模组钩子，必过）；`inworld_click` / `inworld_prompt`：世界物件播报和点击（取决于当前剧情是否出现，出现即验证）

`result.ok` 要求 1–8、10、11 里的必过项（`nav_items` / `repeat` / `choice_click` / `hotspot_prompt` / `hotspot` 在内）；世界物件取决于当前剧情是否出现，属于「出现即验证」。

## 安全与还原

- 开始前备份：游戏根目录的 `nvdaControllerClient.dll`、`BepInEx\plugins` 下的补丁/桩/驱动、`BepInEx\config\sop.a11y.reader.cfg`、`LogOutput.log`、`Player.log`、`Player-prev.log`、`Settings.json`，以及整个存档目录（`GlobalSave.nson` 等）。
- 结束时在 `finally` 里逐文件按 SHA256 还原，并删掉游戏本次新增的存档文件；`drive.log` 会写「还原校验通过」或列出失败项。
- 配置只临时改两项：`语音后端=NVDA`、`退出确认对象名=Exit`（补丁默认该项为空，等于退出确认不生效）。
- 全程不启动 NVDA、不向 NVDA 发任何消息、不读屏。

## 已知限制

- 需要游戏安装在 Windows 本机（需要其 `Managed` 目录的 dll 来编译补丁与驱动）。
- 依赖本机 `gcc`（默认 `D:\w64devkit\bin\gcc.exe`）编译语音桩；可用 `-GccPath` 覆盖。
- 依赖游戏当前版本的对象名/别名（例如退出项 `Exit`、开始项 `Start`）；版本更新后按需调整 `-QuitName` / `-StartName`。
- 语音桩只捕获「补丁要求 NVDA 念」的文本；若把语音后端切成真正的 SAPI，就超出本工具的边界了（所以 F9 用例默认把后端钉在 NVDA，不会切到 SAPI）。
- 启动阶段如果游戏被 Steam 重新拉起，环境变量会丢；脚本同时写了 `%TEMP%\sop_e2e_out_path.txt` / `sop_e2e_speech_path.txt` 旁路文件，插件会回退读取。

## 为什么不许抢焦点

这是用户明确要求：优化不能以「抢占正在工作的用户」为代价。`PostMessage` 对 Unity 窗口无效，一旦退回 `keybd_event`/`SendInput` 就必须先把游戏窗口置前，用户正在编辑的内容会被打断。进程内驱动从根上避免了这个问题，也因此更适合放进 CI 之外的「发布前实机冒烟」流程。
