# 《妹妹、他人、妄想症》项目状态

> **单入口**：接手 / 交接本项目，先读这一页，再按「模块索引」跳转。
> 最后更新：2026-12-25　·　当前阶段：P4–P7（自动化通关已过，待人工真读屏盲测）　·　补丁版本：0.2.0.0

## 1. 项目概况

- 游戏 / 引擎 / 技术栈路线：《妹妹、他人、妄想症》（Steam AppID 3641280，Unity 6000.0.58f2 Mono + Naninovel）→ **Mono / BepInEx 5**
- 安装与还原方式：纯 BepInEx 运行时挂载，**不修改任何游戏文件**；将 `mod/package/` 拷入游戏根目录即安装，删去 `BepInEx/`、`winhttp.dll`、`doorstop_config.ini`、`nvdaControllerClient.dll` 即完全还原。
- 设计依据：[`无障碍可行性验证.md`](../无障碍可行性验证.md)、[`docs/交互形态判定.md`](交互形态判定.md)
- 公开资料检索：见 [`无障碍可行性验证.md`](../无障碍可行性验证.md) §0.1（本机直接以反编译与 140 bundle 实查为准，未依赖未核实的攻略/截图）
- 测试便捷通道：游戏内置 Naninovel 开发者面板（`SceneAssistantUI` / `ScriptNavigatorUI`，已在补丁排除名单中，不注册玩家热键）；自动化测试走独立测试插件 `tools/e2e/driver/`（仅开发期使用，**不进发布包**）
- 构建入口：`mod/build.ps1`；静态验证：`tools/verify.ps1`；提交前守卫：`tools/check-staged.ps1`
- 发布状态：自动化验证通过（166 项无头单测 + 静态守卫 + 零焦点实机 E2E），**待人工真读屏盲测后发正式 Release**

## 2. 模块索引

| 模块 | 代码 / 文档 | 状态 | 证据等级 |
|---|---|---|---|
| 平台层（L1） | `mod/src/SisterOtherParanoiaA11y/{Speech,Nvda,Sapi,Zdsr,KeyEdge,Hotkey,Repeat,UiNav}.cs` | 已就位（`UiNav` 降为默认关遗留；仅保留退出确认任意键取消一处本仓偏离） | 源码 / `compile_check.ps1` |
| 契约层（L2） | `mod/src/SisterOtherParanoiaA11y/A11yHost.cs` | 已就位（零游戏类型依赖） | 源码 / `compile_check.ps1` |
| 文本清洗与纯逻辑 | `TextProc.cs`、`GameLogic.cs` | 已实现并单测覆盖（166/166） | 源码 / 无头单测 |
| 台词 / 快进补念 | `Reader.cs` | 自动化实机已验证（2718+ 句） | 日志 / 零焦点 E2E |
| 选项 | `Choices.cs` | 自动化实机已验证（含 `Dokudami3` 未解锁拒绝代点） | 日志 / 零焦点 E2E |
| 界面键盘（无模式原生焦点） | `NativeFocus.cs`、`UiNav.Game.cs` | 自动化实机已验证（无模式开关） | 日志 / 零焦点 E2E |
| 场景热点（`@waitClick`） | `Hotspots.cs` | 自动化实机已验证（含 `Igusa4` 40 次与 `Ending` 4 次 `once:true`） | 日志 / 零焦点 E2E |
| 世界眼窗与线索朗读 | `InWorld.cs` | 自动化实机已验证（含 `Igusa4` 眼窗线索朗读与 8s 转场冷却） | 日志 / 零焦点 E2E |
| 交互界面与演出提示 | `SceneCue.cs` | 自动化实机已验证（`@showUI` / `PlayCreditsMovie`） | 日志 / 零焦点 E2E |

## 3. 证据索引

- 反编译 / 资源扫描（均在仓库外本地目录，不入库）：`Assembly-CSharp.dll`、`Elringus.Naninovel.Runtime.dll`、140 个 Addressables bundle（107 剧本、11 个 `ClickAdvanceTarget`、54 个 `WorldScriptTriggerButton`、31 个 `ScriptTriggerButton`）。
- 零焦点实机 E2E 运行日志（不入库）：覆盖启动提示、无模式菜单导航、退出确认与任意键取消、开始游戏、剧情台词、重读、选项（含未解锁）、热点、`InWorld` 眼窗、`HiyakawaInputUI`、`Sister_CG1_SearchBad` 透明按钮直至 `Ending2` 一周目通关。
- 未解释现象（unknowns）：真实 NVDA / 争渡读屏语音节奏与用户听感、关闭补丁后的完整人工回归尚未执行。

## 4. 待实机验证

- [ ] 关掉补丁后游戏行为完全不变（`测试问卷.md` 回归节）
- [ ] 在真实 NVDA / 争渡环境下完整走一遍 `测试问卷.md`（验证语速、打断/排队听感与 `F9` 切后端）
- [x] 测试便捷通道仅在测试驱动 `tools/e2e/`，发布包 `mod/package/` 不含任何测试插件或测试热键（`release.ps1` 与 `check-staged.ps1` 守卫）
- [x] 无模式原生焦点零焦点实机 E2E（不按 `Ctrl+Alt+Shift+R` 完成菜单、退出确认取消、开始游戏、剧情与探针）

## 5. 遗留缺陷

| 缺陷 | 影响界面 / 操作 | 替代路径 | 登记位置 |
|---|---|---|---|
| 2D 碰撞体热点/眼窗使用数字键 1-9 | `@waitClick` 47 处、世界眼窗 | 按语音提示数字键 1-9（走游戏内部入口，不模拟鼠标） | `docs/交互形态判定.md` §5 |
| 纯图调查热点无游戏文本 | `SmartPhone_CG_UI` 等 | 播报中文方位/编号标签，不剧透 | `docs/交互形态判定.md` §5 |
| `Choices` / `InWorld` / `NativeFocus` 含低频轮询 | 选项、眼窗、面板切换 | 0.15s–0.6s 低开销刷新，引擎无对应事件 | `docs/交互形态判定.md` §5 |

## 6. 下一步 / 交接

- 下一步：由用户在装有 NVDA / 争渡的真机上安装 `mod/package/` 试跑，按 `测试问卷.md` 勾选并确认无听感/键位冲突后用 `mod/release.ps1` 打包发布。
- 接手前必须知道：本项目已于 `v0.2.0.0` 对齐 `Framework 0.2.7.2` 第 0 条纪律，默认使用 `NativeFocus` 无模式原生焦点；不要把 `CfgMenuNav` 改回默认 `true`。
- 不要动：L1 平台层文件不要引入任何 `Assembly-CSharp` / `Naninovel` 类型；仓库内绝不入库剧本原文、截图或 `speech.log`。

## 7. 变更记录

| 日期 | 版本 | 变更 |
|---|---|---|
| 2026-12-25 | 0.2.0.0 | 对齐 Framework 0.2.7.2：建立本状态页与 `docs/交互形态判定.md`；上线无模式 `NativeFocus.cs`，`UiNav` 降为默认关遗留并撤回 L1/L2 偏离 |
| 2026-12-25 | 0.1.0.3 | 完整一周目零焦点 E2E 通关（85 剧本 / 2718+ 句 / 0 英文泄漏），修复结局 `once:true` 软锁、眼窗线索朗读与 `SceneCue` |
