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
| 0.1.0.2 | 开发中（**已实机验证部分项**） | 修三条实机反馈：导航开关键改 Ctrl+Alt+Shift+R、世界物件播报、开发者面板排除 |

## 0.1.0.2（开发中）

### 修复（依据用户第一次实机验证反馈，m00796）

1. **导航开关键与游戏热键冲突** —— 平台层原来写死 Tab（UiNav.cs:1498，上游 Framework
   与四个姊妹作全都如此），本作游戏自己也占用 Tab 切界面，两边互相抢。
   契约层新增「只增不改」的钩子 A11yHost.GameNavTogglePressed（不填 = 退回 Tab，上游行为
   逐字节不变），本作填成读配置项，默认 **Ctrl+Alt+Shift+R**（Hotkey.cs 的组合键解析）。
   启动提示里的按键也会跟着配置项念出来。
2. **剧情中动态出现的可点物件察觉不到** —— 新增 InWorld.cs：每 0.6 秒扫一遍场景里的
   
ysec.UI.WorldScriptTriggerButton（世界脚本触发器）、Projects.Background.StarClickHandler
   （星星）、
ysec.UI.WorldHoverTrigger（悬停触发器），按**屏幕位置**排序后最多播报 9 项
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
   清单（work/ui_inventory.txt，60 个根面板），不是猜的。

### 新增配置项

- 朗读 →「世界物件播报」（默认开）
- 界面导航 →「导航模式开关键」（默认 Ctrl+Alt+Shift+R，留空 = 停用）

### 诚实记录

- 三条修复都是**离线实现 + 编译通过**，尚未在游戏里跑过；动态物件扫描的范围
  （只覆盖上面三类组件）也需要实机确认有没有漏掉的形态。
- 热点 / 世界物件的数字键与选项共用 1-9，优先级：选项 → @waitClick 热点 → 世界物件。
## 0.1.0.1（开发中）

> 状态：编译通过（0 警告 0 错误）、安装包组装成功；**尚未实机复测**。

### 修复

- **界面导航朗读英文标识符 / 对象名**（用户反馈）：Framework 的 A11yHost 有四个
  逐作标签钩子（`GameTextIsNoise` / `GameLabelOf` / `GameGroupName` /
  `GameGroupPriority`），0.1.0.0 一个都没填，L1 只能退回到 `gameObject.name`，
  于是「SkipButton」「CustomFullPrinter」这类名字被念出来。本版四个钩子全部填实。
- 别名表**不是猜的**：用 UnityPy 直接读游戏 Addressables 里的 UI 预制体，导出
  `对象名 | 控件类型 | 静态文字 | 层级路径` 清单（418 行，Button 331 /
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
> 完成测试问卷**（尤其第 8 节回归：关掉补丁游戏行为不变）。发布前必须补测。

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
- 游戏原生占用键表、UiNav 别名表 / 退出确认名 / 排除名：待 P1 探针转储后填。
