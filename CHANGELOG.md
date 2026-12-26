# CHANGELOG

## 版本方案

- 版本号四段纯数字 `主.次.修.补`（BepInEx 对含字母的版本号会**静默跳过整个插件**）。
- 主：不兼容的安装方式 / 配置变更；次：新功能；修：修复；补：文档 / 合规 / 构建。
- csproj `<Version>` 与 `BepInPlugin` 版本号必须一致（build.ps1 强制校验）。

## 版本清单

| 版本 | 状态 | 说明 |
|---|---|---|
| 0.1.0.0 | 开发中（**尚未实机复测**） | 首版：台词 / 选项 / 热点 / 界面导航 |
| 0.1.0.1 | 开发中（**尚未实机复测**） | 修复界面导航朗读英文标识符 / 对象名 |
| 0.1.0.2 | 开发中（已完成构建 + 无头单元测试 + 静态自检 + **零焦点实机 E2E**，尚未人工盲测） | 修三条实机反馈：导航开关键改 Ctrl+Alt+Shift+R、世界物件播报、开发者面板排除 |
| 0.1.0.3 | 已完成构建 + 166 项无头单测 + 静态自检 + **零焦点完整通关 E2E（85 剧本 / 2718 句 / 0 泄漏）** | 完整通关递归打磨：修复结局 `once:true` 热点软锁与透明按钮射线误排、眼窗线索文字朗读、蜘蛛网节点命名与交互界面提示 |
| 0.2.0.0 | 已完成构建 + 166 项无头单测 + 静态自检 + **无模式零焦点实机 E2E**（待人工真读屏盲测） | 对齐 Framework 0.2.7.2 第 0 条纪律：新增 L3 无模式原生焦点 `NativeFocus.cs`，取消必按 `Ctrl+Alt+Shift+R` 模式开关，`UiNav` 降为默认关遗留并撤回 L1/L2 偏离 |
| 0.2.0.1 | 已完成构建 + 199 项无头单测 + 静态自检 + **无模式零焦点实机 E2E**（待人工真读屏盲测） | 修复长文本朗读截断、无鼠标悬停直读选择/调查项本地化描述（`HoverText.cs`）、新增三语场景画面描述/口述影像（`zh/ja/en`） |

## 0.2.0.1

### 玩家实机反馈修复与体验升级

1. **修复长文本朗读不全（`Reader.cs` / `SpeechQueue.cs` / `GameLogic.cs` / `InWorld.cs`）**：
   - 修复 `Reader.OnPrintStarted` 在 `args.Append == true` 追加段时传 `interrupt: true` 掐断前半句的问题，改为 `interrupt: false` 接续排队。
   - 隔离辅助打印机（`PopupMessage` / `EyeMessage*`），防止悬停气泡或眼窗打印机打断主剧情长段独白。
   - 新增 `GameLogic.SplitSpeechChunks` 与 `SpeechQueue`（严格经由 `Repeat` 唯一出口），对超过 140 字符的长句按自然句界自动分段排队朗读并完整写回重读缓冲区，连 `Backspace` 重读长句也同步分段防截断（针对争渡 ZDSRAPI 与部分 TTS 合成器长串截断）。
   - 移除 `InWorld.ReadSiblingPrinterText` 中 40 字硬截断，完整朗读眼窗线索。
2. **修复选择 / 调查场景信息缺失——无鼠标悬停直读本地化文本（`HoverText.cs` / `NativeFocus.cs` / `Hotspots.cs`）**：
   - 经全库资源实查，本作商店（`OP_Store_UI`）、手机（`SmartPhone_CG_UI`）、人物选择（`Circle_UI`）、牡丹/姐姐/烟草画面调查、地图（`MapUI`）以及 10 处 `@waitClick` 场景热点均通过 `EventTrigger(PointerEnter)` 或 `WorldHoverTrigger.onPointerEnter` 绑定 `PlayScript`（`@print {T_...}`）。
   - 新增 `HoverText.cs` 直接只读提取 `PlayScript.scriptText` 中的 `{T_...}` 键，并从游戏自身的 `ITextManager("Script")` 解析当前语言下的本地化文本，在焦点移动或热点播报时直接念出——**全程不模拟鼠标悬停、零副作用、自动支持中/日/英三语**。
3. **新增多语言场景画面描述 / 口述影像（`GameLogic.DescribeSceneAudio` / `SceneCue.cs` / `InWorld.cs`）**：
   - 参考无障碍电影口述影像讲述人实践，在关键视觉与调查画面展开时以 `interrupt: false`（不打断台词）插播客观、简练、不剧透的画面构图描述，跟随游戏 `ILocalizationManager.SelectedLocale` 自动切换 `zh` / `ja` / `en` 三语；可在配置项「场景画面描述（口述影像）」中随时开关。

## 0.2.0.0

### 对齐 Framework 0.2.7.2 第 0 条纪律（像游戏本身就有无障碍，不像外挂）

1. **新增无模式原生焦点补全与朗读（`NativeFocus.cs`，L3）**：
   - 菜单（标题 / 存读档 / 设置 / 确认框）、蜘蛛网主枢纽（`SpiderUI`）、各调查画面（商店 / 手机 / 人物选择 / 画面调查 / 姐姐房间 / 结局透明按钮 `Sister_CG1_SearchBad`）与读心输入（`HiyakawaInputUI`）打开时，**无需按任何补丁专属模式键**，直接用方向键移动游戏原生 `EventSystem` 焦点（同步高亮与音效）、回车/空格原生激活；普通剧情期间不拦截输入，空格/回车照常推进剧情。
   - 蜘蛛网 5 个角色节点直接归入同一扁平焦点列表（锁定提示自动排在末尾），上下键直接切换角色，不再需要 `PageUp/PageDown` 跨 5 个单元素组。
   - 退出确认（`ExitButton`）与任意键取消、滑条左右键调值、输入框原生聚焦编辑均在无模式下原生支持。
2. **遗留 `UiNav` 降级与 L1/L2 回归纯净**：
   - 按 `Framework 0.2.7.0` §7，`CfgMenuNav` 默认值改为 **`false`**（仅作遗留兜底保留），启动提示与 `SceneCue` 提示不再引导玩家按 `Ctrl+Alt+Shift+R`。
   - 撤回 `v0.1.0.3` 在 `A11yHost.cs` / `UiNav.cs` 新增的 `GameBypassRaycast` 偏离，`Sister_CG1_SearchBad/Object1` 由 L3 `NativeFocus` 原生收集，L1/L2 恢复与上游一致（仅保留 0.1.0.2 记录的退出确认任意键取消）。
3. **补齐 Framework 0.2.7.2 必交文档**：
   - 新增 [`docs/交互形态判定.md`](docs/交互形态判定.md)（B 类为主 + C 类兜底，逐界面清点、X1–X9 反模式自查与遗留登记）。
   - 新增 [`docs/project_status.md`](docs/project_status.md)（项目状态单入口、模块证据分级与待实机清单）。
   - 补全 [`无障碍可行性验证.md`](无障碍可行性验证.md) `§0.1`（公开资料检索）与 `§0.2`（测试便捷通道）。

## 0.1.0.3

### 完整通关实机验证驱动的递归修复与体验升级

1. **修复结局 `@waitClick once:true` 软锁与场景热点体验**（`Hotspots.cs`）：
   - 同步 `WaitClick.Execute` 的 `once:true` 逻辑：跳过已写入 `Clicked_<id>` 的热点，修复 `Main/Ending/Ending` 连续 4 次热点点击时误点旧项导致的软锁。
   - 补全 `OnCommandExecutionFinish` / `OnStop` 清理，热点结束后立即撤销重读优先项；播报改为不打断上一句台词并推入重读缓冲区（`Repeat.Push`）。
   - 全库 9 个热点 id 映射为中文名（老人 / 女高中生 / 上班族 / 小孩 / 晚餐 / 茧 / 门 等），不再念英文 id。
2. **修复结局 `Sister_CG1_SearchBad/Object1` 透明按钮不可导航卡关**（`A11yHost.cs` / `UiNav.cs` / `UiNav.Game.cs`）：
   - 结局画面的 `Object1` 同时挂了 `AlphaHitTestButton` 与全透明 `Image (a=0)`，L1 中心点射线检测会误判为不可见，导致进入导航听到「当前界面上没有可操作的项目」。
   - L2 契约层新增可选钩子 `A11yHost.GameBypassRaycast`（空则保持上游行为不变），L3 对所属 `CustomUI` 可见且未隐藏的 `AlphaHitTestButton` / `ScriptTriggerButton` 放行射线判定。
3. **世界眼窗线索朗读与降噪**（`InWorld.cs`）：
   - 新增同级 `TextPrinter` → `ITextPrinterManager` 文本读取：在 `Igusa4` / `Prologue3` / `Parents4` 等眼窗谜题中，自动读出每扇窗口对应的 `EyeMessage` 本地化线索文字，拼成「`右侧窗口「……」`」，让视障玩家与明眼玩家获得同等线索（不涉及剧透）。
   - 过滤背景装饰星星（`StarClickHandler`，7 颗不消失且不推进剧情，反复刷屏并劫持退格重读）与纯音效装饰窗口（`sfxOnlyOnClick` / 空剧本）；过滤已点击的一次性窗口；`@waitClick` 等待期间让位给 `Hotspots`。
   - 对无变量门禁的直接转场窗口（如 `Igusa_End`）点击后增加 8 秒重扫冷却，避免 6.7 秒消散动画期间把正在消失的陷阱窗口再报一遍诱导误点 Game Over。
4. **交互界面自动提示（新增 `SceneCue.cs`）**：
   - 当 `@showUI` 打开蜘蛛网、商店、手机、人物选择、画面调查、读心输入等交互界面，或 `PlayCreditsMovie` 播放制作人员名单时，温和播报（不打断上一句台词）并提示导航组合键，消除「剧情突然停住一片安静」的盲区。
5. **界面导航分组与标签细化**（`UiNav.Game.cs` / `Plugin.cs`）：
   - `GameGroupName` / `GameGroupPriority` 沿父链向上查 Canvas 根名，修复标题画面等界面一直念泛称「面板」的问题；蜘蛛网 5 个角色节点细化为「蜘蛛网·父母节点 / 冷川 / 伊草 / 牡丹 / 鱼腥草」，锁定节点降权排在最后；交互调查面板优先级（5）高于对话控制栏（10）。
   - 修复 `Object2` / `Object2 (1)` 与 `Object4` / `Object4 (1)` 同名冲突（「画面热点 2 之 2」）。
   - `退出确认对象名` 默认值由空改为实查确认的 `ExitButton`，开箱即用。
6. **构建与自动化测试基础设施**：
   - `mod/build.ps1` 的 NVDA Controller Client 下载链接固定到版本化路径（`/releases/2026.2/`），避免官方 `stable/` 滚动升级后 404。
   - `tools/e2e/build_stub.ps1` 新增 MSVC `cl.exe` 自动回退（无 `gcc` 时直接用 Visual Studio 编译语音桩）。
   - `tools/e2e/run_e2e.ps1` 接入 `find_gamedir.ps1` 自动定位游戏目录、支持无预置配置文件与自动隔离/还原旧版 `SopAccess.dll`，并新增 `-Scenario playthrough` 完整无障碍通关驱动。
   - 抽取纯逻辑 `GameLogic.cs` 并新增 `GameLogicTests.cs`，无头单元测试由 128 项扩充至 166 项。

## 0.1.0.2（开发中）

### 修复（依据用户第一次实机试跑反馈）

1. **导航开关键与游戏热键冲突** —— 平台层原来写死 Tab（上游 Framework
   与四个姊妹作全都如此），本作游戏自己也占用 Tab 切界面，两边互相抢。
   契约层新增「只增不改」的钩子 A11yHost.GameNavTogglePressed（不填 = 退回 Tab，上游行为
   逐字节不变），本作填成读配置项，默认 **Ctrl+Alt+Shift+R**（Hotkey.cs 的组合键解析）。
   启动提示里的按键也会跟着配置项念出来。
2. **剧情中动态出现的可点物件察觉不到** —— 新增 InWorld.cs：每 0.6 秒扫一遍场景里的
   `nysec.UI.WorldScriptTriggerButton`（世界脚本触发器）、`Projects.Background.StarClickHandler`
   （星星）、`nysec.UI.WorldHoverTrigger`（悬停触发器），按**屏幕位置**排序后最多播报 9 项
   「画面上有 N 个可以点击的地方：1 …」，数字键直接触发。触发走游戏自己的入口
   （反射调私有 OnMouseDown / TryFireEnter），**不模拟鼠标、不 SendInput**；
   复刻了游戏的门禁（clicked 已点过 / spawnGateOpen 出现动画未完成 /
   EyeRevealEffect.CanStartDissolve 未就绪 / IUIManager.AnyModal 被界面挡住），
   不可点时播报原因而不是假装能点。
   选项检测也加了兜底：IChoiceHandlerActor.Choices 轮询拿不到时，改为从
   ChoiceHandlerPanel.ChoiceButtons（反射 protected 属性 → ChoiceHandlerButton.ChoiceState）
   读按钮，选中走 ScriptableButton.UIComponent.onClick.Invoke()。
3. **无作用 / 开发者遗留面板应隐藏** —— 排除的对象名 默认值扩到三类：滚动条、
   Naninovel 开发者界面（SceneAssistantUI / ScriptNavigatorUI / ExternalScriptsUI /
   ColorPicker / ColorField）、以及调试界面里的字段控件（变量输入、数值字段、下拉、
   开关、脚本字段、列表、PlayScriptButton 等）。名字全部实查自 Addressables 的 UI 预制体
   清单（开发者本地调查产物，不入库），不是猜的。

### 新增配置项

- 朗读 →「世界物件播报」（默认开）
- 界面导航 →「导航模式开关键」（默认 Ctrl+Alt+Shift+R，留空 = 停用）

### 诚实记录

- 三条修复都是**离线实现 + 构建通过 + 无头单元测试通过**。用户第一次试跑反馈针对的是
  改动前的构建；改完之后**尚未再进游戏复测**，动态物件扫描的范围（只覆盖上面三类组件）
  也需要实机确认有没有漏掉的形态。
- 热点 / 世界物件的数字键与选项共用 1-9，优先级：选项 → @waitClick 热点 → 世界物件。

### 同版本修正（未升号）

> 0.1.0.2 构建与测试收尾阶段完成的修复，不单独升版本号；仍未实机复测。

- **新增无头单元测试工程** `tests/SisterOtherParanoiaA11y.Tests`（net8.0 控制台）：
  链接真实的 `TextProc.cs` / `Repeat.cs` / `Hotkey.cs`，Unity 与语音用桩替代，
  覆盖文本清洗、重读缓冲区、组合键解析。`dotnet run --project
  tests/SisterOtherParanoiaA11y.Tests/SisterOtherParanoiaA11y.Tests.csproj -c Release`，
  退出码 0 = 全过、1 = 有失败。它**不覆盖** UiNav / Reader / Choices / Hotspots /
  InWorld 的时序与真实发声，那部分仍由 `测试问卷.md` 承载。
- **重读缓冲区统一**：台词、选项、场景热点、世界物件播报全部经 L1 `Repeat` 缓冲区；
  重读键统一调 `Repeat.Again()`（有选项时先念选项，选项消失后退回台词）；
  「朗读时带上说话人」配置真正生效（`Reader.Compose` 按配置拼前缀，旁白无前缀）；
  `Append` 追加段只念新增部分，整句仍记入缓冲区供重读。
- **输入阻塞恢复修复**：导航模式结束 / 异常退出时，`IInputManager.ProcessInput`
  按进入前的原值恢复，不覆盖游戏自己关闭的状态。
- **静态守卫与发布包完整性**：`tools/lint_repeat.ps1` 检查重读播报只从 `Repeat`
  一个出口走（`compile_check.ps1` 会调用它）；`tools/compile_check.ps1` 静态检查
  L1 八文件清单与「L1 不直接引用 `Plugin.`」，并用**不引用 `Assembly-CSharp` 的
  临时工程编译通过**来证明 L1 无游戏类型依赖；`tools/check_version.ps1` 校验
  csproj 与 `BepInPlugin` 版本一致；`tools/verify.ps1` 把版本 / 重读 / 无头单测
  串成一条命令（`-GameDir` 时追加编译与 L1 自检）；`mod/release.ps1` 做发布红线
  自检（禁开发文件、校验 zip 条目分隔符 `/`、必含 `LICENSE` / `NOTICE.md` / 更新日志）。
- **退出确认真正「按别的键取消」**（独立审计 FAIL 1）：确认提示语一直说「按别的键取消」，
  但旧实现只在换项、8 秒超时、退出导航时清确认 —— 按 F9 或字母键不会取消，玩家
  以为取消了，再按回车就真的关掉游戏。现在 `UiNav.Update` 在确认悬而未决时读到任意
  按键即取消（静默，不额外播报以免打断方向键 / F9 的播报）。这是平台层 `UiNav.cs`
  的一处**本仓偏离**（Framework 原版没有这段；本仓 `UiNav.cs` 此前已因逐作钩子不同），
  已在此记录，升级平台层时需重新移植。
- **安装包内 `NOTICE.md` 许可链接修复**（审计 FAIL 2）：`build.ps1` 复制到包根时把
  `](mod/licenses/` 改写成 `](licenses/`，解压后链接不再指向不存在的 `mod\`；
  仓库里那份保持 GitHub 可见路径。
- **旧版本包卫生**：`release.ps1` 打完 zip 会检查 `dist\` 里其他版本并醒目告警
  （上传 Release 时容易抓错文件），确认不要了可加 `-PurgeOld` 清理，默认不删。
- **导航开关键单键告警**：配置允许单键，但会与游戏按键 / F9（切换语音后端）冲突。
  现在启动时对「能解析且不带修饰键」的导航键写一条 `LogWarning`，配置说明也从
  「必须用组合键」改为「强烈建议」（程序只警告、不阻止）。

### 实机 E2E（零焦点，0.1.0.2 构建）

> 用户要求「用自动化测试单元打开游戏亲自跑一遍全流程」，且不得抢用户焦点（m00882）。
> 工具在 `tools/e2e/`，仅供开发者，**不进安装包**；产物与台词留在仓库外的运行目录。

- **进程内驱动**：测试插件（`tools/e2e/driver/`）用 Harmony 替换 `UnityEngine.Input` 的
  `GetKey` / `GetKeyDown` / `GetKeyUp` / `anyKeyDown`，让模组以为有按键；剧情推进走 Naninovel
  公开的 `IInputSampler("Continue").Activate(1f)`；选项用 `ScriptPlayerExtensions.PlayTransient`
  注入临时 `@choice` 脚本，在真实引擎里触发选项面板。
- **零系统输入**：脚本里没有 `SetForegroundWindow` / `SendInput` / `keybd_event` /
  `PostMessage` / `AttachThreadInput`；游戏用 `SW_SHOWNOACTIVATE` 启动在 `CreateDesktopW`
  新建的独立桌面上，用户桌面前台窗口不变（脚本启动前后对比句柄）。
- **无真实发声**：`nvdaControllerClient.dll` 换成同名静音日志桩（导出同名函数、
  `testIfRunning` 返回 0），模组选中 NVDA 后端，播报文本只写日志文件。
- **可还原**：跑前备份 11 个文件（两个 nvda 客户端 DLL、模组 DLL、配置、日志、存档目录），
  跑后逐文件 SHA256 校验并删除本次新增的部署文件。
- **实跑结果**（最新 `20261111-074820` 运行目录）：`ok=true`，17 个里程碑全为真：
  first_line / engine_ready / startup_hint / nav_enter / nav_items / quit_confirm /
  quit_cancel_ok / quit_cancel / start_game / story_lines / repeat / choice /
  choice_click / single_choice / single_choice_click / hotspot_prompt / hotspot。
  语音日志实录到真实剧本的选项「出现 1 个选项。第 1 项：根っからの悪人に思えない。
  今なら心を改めてどうにか生きていける。。按数字键选择。」，随后探针注入第二项后
  变成「出现 2 个选项……」，按 `2` 播报「已选择：あんなバカヤンキー、因果応報か。」；
  单选探针按 `1` 播报「已选择：こんな人、知りません。」；热点探针播报
  「等待场景点击：可用热点 1 个，按 1 到 1 键触发，或用鼠标点击画面。」
  「热点 e2e_probe 当前不可点。」；更长的两次运行还覆盖到世界物件播报与数字键触发
  （`inworld_prompt` / `inworld_click`）。
- **本作选项机制（P0 全库实查，107 个剧本 / 75 种命令）**：全库**没有传统 `@choice`
  多选项列表**，只有 4 处 `Naninovel.Commands.AddChoice`（别名 `choice`）——
  `Main/Dokudami/Dokudami3` 两处（唯一的二选一）、`Main/Dokudami/Dokudami4` 一处单选、
  `Main/Igusa/Igusa4` 一处单选。选项是「漂在画面上的一句台词」，多数只有一个、必须选中
  才能继续（`@stop` 停住），所以选项播报与数字键选中是**主线必经**而非锦上添花。
  选项面板有 `ChatReply` / `ButtonArea` / `ButtonList` 三种皮肤；另有 `@waitClick` 47 处
  （`Cocoon` 40、`Door` 3、`Dinner` 3、`Bad_Person1..4`）与 `@lockInput` 33 处（2–10 秒屏蔽输入）。
  剧本里 `MindReadingSideUI`（`mindUI`）与 `HiyakawaFlowCommand`（`hiyakawaFlow`）**各 0 次**，
  读心输入界面正常流程可能遇不到。
- **E2E 排障记录**：探针一度全部失败，根因是剧情阶段的「卡住救援」把界面导航打开后没关，
  而 `Plugin.HandleDigitKeys()` 在导航模式下直接跳过数字键；驱动已加 `EnsureNavOff()`
  （探针按数字键前先关导航）与「没听到『已选择』就重按一次」的重试。
- **热点探针的做法**：`@waitClick` 的 `id` 是必填参数（Cecil 实查 `[RequiredParameter]`，
  别名 `id`），临时脚本里不给 id 命令根本不执行；所以探针改为反射构造一个 `WaitClick`
  命令实例（`FormatterServices.GetUninitializedObject` + `StringListParameter` 隐式转换）
  直接调用模组 `Hotspots.OnCommandExecutionStart`，验证播报与数字键失败提示。
  **仍未覆盖**：真实剧情里场景热点被点中的成功路径（`已点击热点 X。`）——需要实机走到
  对应剧情，按 `测试问卷.md` 人工盲测；F9 语音后端切换默认不测（本机装争渡，
  切过去会真的发声）。
## 0.1.0.1（开发中）

> 状态：编译通过（0 警告 0 错误）、安装包组装成功；**尚未实机复测**。

### 修复

- **界面导航朗读英文标识符 / 对象名**（用户反馈）：Framework 的 A11yHost 有四个
  逐作标签钩子（`GameTextIsNoise` / `GameLabelOf` / `GameGroupName` /
  `GameGroupPriority`），0.1.0.0 一个都没填，L1 只能退回到 `gameObject.name`，
  于是「SkipButton」「CustomFullPrinter」这类名字被念出来。本版四个钩子全部填实。
- 别名表**不是猜的**：用 UnityPy 直接读游戏 Addressables 里的 UI 预制体，导出
  `对象名 | 控件类型 | 静态文字 | 层级路径` 清单（Button 331 /
  Scrollbar 23 / TMP_InputField 13 / Slider 13），逐条按用途给中文。
- 兜底顺序：输入框角色 → 滑条用途 → 平表 → 编号型热点（Object1 / Person2 /
  mobm1 …）→ 下拉框 → 开发者面板泛称 → **按位置序号**（「关系图节点 2」
  「人物 1」）。任何一个英文标识符都不会再被念出来；名字本身是日文 / 中文的
  原样交给 L1，不做替换。
- 默认排除滚动条与 Naninovel 开发者调试界面（`SceneAssistantUI` /
  `ExternalScriptsUI` / `ScriptNavigatorUI`），滚动请用 PageUp / PageDown。

### 已知限制

- 非 Button / Toggle / Slider / InputField 的控件（TMP_Dropdown、Scrollbar）
  L1 会在标签后追加类型名后缀；A11yHost 契约没有改写后缀的钩子，L1 冻结不改。

## 0.1.0.0（开发中）

> 状态：编译通过（0 警告 0 错误）、安装包组装成功；**尚未在装有 NVDA 的实机上
> 完成测试问卷**（尤其第 13 节回归：关掉补丁游戏行为不变）。发布前必须补测。

### 新增

- **台词朗读**：`ITextPrinterManager.OnPrintStarted` 全量朗读（本作 0% 配音），
  说话人前缀（旁白无前缀）、Append 追加重读缓冲、快进（OnSkip）期间静默 + 停止后补念。
- **选项**：`IChoiceHandlerManager.Actors` 轮询（每帧去重），一次念完并编号；
  数字键 `1`-`9` 经 `IChoiceHandlerActor.HandleChoice(id)` 选中；
  Locked 选项只播报「（未解锁）」、不替玩家点。
- **场景热点（本作特有形态）**：`@waitClick`（全库 47 处）等待时播报；
  数字键 `1`-`9` 经反射 `nysec.UI.ClickAdvanceTarget.registry` / `clickedThisFrame`
  触发（走游戏自己的 ConsumeAnyClick，不模拟鼠标）。
- **界面导航**：UiNav（Framework L1）每帧扫描 uGUI Selectable；
  导航模式期间暂停 Naninovel 输入（防空格误推进，退出立即恢复）。
- **文本清洗（TextProc）**：ruby 注音 → 「正文（注音）」（全库仅 2 处）、
  字面 `\n` → 空格、全角空格折叠、纯符号行不读。
- 语音后端链 Tolk → NVDA → 争渡 → SAPI，`F9` 循环切换；`Backspace` 重读。

### 与旧模组（NVDA 插件方案 v1.2.0）的差异

- 旧代码钩 `CustomCommands.MindReadingSideUI` / `ChoiceCommand`——当前游戏版本
  **已不存在**这两处（P0 反编译实查）；本版改走 Naninovel 标准事件。
- 旧版场景点击用 Win32 SendInput 模拟鼠标；本版反射游戏内部热点注册表。
- 本版**没有 Harmony 补丁**（Naninovel 全部有公开事件）。
- 未实现（旧版有 / 待后续）：对话历史、剧本诊断转储（DumpCurrentScript）。

### 未实机验证项（诚实记录）

- 全部功能均为「反编译实查 + 旧模组实机经验」推导，**尚未实机复测**。
- 限时选择：P0 未发现本作有限时选项机制，待实机复核（若存在，只允许拉长）。
- 游戏原生占用键表、退出确认对象名：待实机转储 / 实机确认后补全。
  （UiNav 别名表已在 0.1.0.1 从 Addressables UI 预制体填实，不再是待办。）
