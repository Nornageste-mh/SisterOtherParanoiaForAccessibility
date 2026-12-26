# SisterOtherParanoiaForAccessibility

本仓库是**专门针对 Steam 游戏《妹妹、他人、妄想症》（Sister Other Paranoia，AppID 4240150）** 的屏幕阅读器
辅助补丁 —— 一个游戏内 **BepInEx 5 插件**（`SisterOtherParanoiaA11y.dll`，基于 [A11yFramework](https://github.com/Nornageste-mh/Framework)），
文字直接交给读屏 DLL（Tolk / NVDA Controller Client / 争渡读屏 ZDSR / Windows SAPI），
界面用键盘操作，激活时直接走游戏自己的原生 `EventSystem` 焦点与控件入口，没有模式键。

- 当前版本：**0.2.0.1**（见 `CHANGELOG.md`；0.2.0.0 把界面操作升级为**无模式键**：
  界面一出现就能用 `↑`/`↓` 浏览、`Enter`/`Space` 激活，默认走游戏原生 `EventSystem` 焦点；
  0.2.0.1 修复三处实机反馈：长文本自然分句排队防截断与 `Append` 不打断、无鼠标悬停直读选择/调查场景本地化描述、新增三语场景画面描述/口述影像。判定与遗留见下面的「交互形态判定摘要」）

> ## 🎮 关于本作
>
> | | |
> |---|---|
> | 中文名 | **妹妹、他人、妄想症** |
> | 英文名 | Sister Other Paranoia |
> | 开发 | **HazeDenki** |
> | 发行 | **Serenity Forge** |
> | Steam | [AppID 4240150](https://store.steampowered.com/app/4240150/) |
> | 发售 | 2026 年 8 月 14 日 |
> | 引擎 | **Unity 6000.0.58f2（Mono）+ Naninovel**，64 位 |
>
> **这个补丁是玩家自制的第三方工具，与 HazeDenki、Serenity Forge 没有任何关系，
> 也没有得到他们的授权或背书。** 游戏的著作权归 HazeDenki 所有，
> 本仓库只发布自己的补丁代码与文档，不含任何游戏资源。
>
> 脚注（哪些是本仓库亲自核实的）：
>
> - **开发 / 发行 / 发售日期**：由项目维护者在 Steam 商店接口核实
>   （Steam 接口 `appids=4240150` 返回的开发者是 `HazeDenki`，发行是 `Serenity Forge`，发售日期为 `2026 年 8 月 14 日`）
> - **引擎与位数**：本机核实 —— `SisterOtherParanoia.exe` 的版本资源里
>   `FileVersion = 6000.0.58.9625317`，`globalgamemanagers` 为 `6000.0.58f2`，PE 头是 64 位（`0x8664`），
>   托管目录含 `Elringus.Naninovel.Runtime.dll`
> - **本仓库的结论都是在 Steam 正版上实测的**，未在其它版本或第三方补丁上验证过

---

> ## ⚠️ 郑重警告（请务必阅读）
>
> - 本项目是 **Vibe coding 产物**（AI 辅助生成），**非官方**，
>   与开发 **HazeDenki**、发行 **Serenity Forge** **没有任何关系**。
> - **请务必支持正版：本辅助仅面向已在 Steam 购买《妹妹、他人、妄想症》的玩家。**
>   **强烈要求每一位使用者通过 Steam 购买正版游戏。** 我们坚决反对任何形式的盗版、
>   破解、未授权传播；请勿将本工具用于协助获取或游玩盗版副本。
>   **这个补丁是让你能玩上这款游戏，不是让你不必买它** ——
>   HazeDenki 的劳动成果值得被正当地支持。
> - 本项目**不保证可用、不保证稳定**，代码可能存在各种问题（兼容性、稳定性、安全性等），
>   **无任何维护承诺**。使用风险自负，仅供个人学习/研究参考，请勿用于商业或分发牟利。
> - **建议在完全理解代码的前提下再使用**，自行承担一切后果。
> - 本仓库**不包含任何游戏资源**，只发布运行时补丁代码与文档。
> - **如您是 HazeDenki 或 Serenity Forge 的成员**，或本作的版权方，认为本仓库有任何不妥，
>   请联系我们，我们会立即配合调整或移除。

---

## 说明

本补丁的作用：让使用读屏软件的玩家，也能基本正常地游玩《妹妹、他人、妄想症》。

- 游戏是 **Unity + Naninovel 引擎**的视觉小说 —— 对读屏软件来说整个窗口是一片空白。
  补丁通过 BepInEx 在游戏进程内挂载，直接订阅 Naninovel 公开事件与遍历可见 `CustomUI` 控件，
  把台词、选项、场景热点、世界眼窗与界面控件名称直接交给读屏 DLL，
  激活时直接走游戏原生 `EventSystem` / `Button.onClick` / `IChoiceHandlerActor.HandleChoice` / 碰撞体内部入口，
  所以**不需要读屏软件做任何特殊适配**。
- 朗读剧情：说话人 + 台词（旁白无前缀）。本作全库 107 个剧本、3,227 行台词，**没有配音**
  （剧本里没有配音命令，P0 全库扫描实查），全部台词都靠这个通路；快进停下时会补念停在的那一句。
- 朗读选项，并用数字键 `1`–`9` 选择（走 Naninovel 自己的 `IChoiceHandlerActor.HandleChoice`，与鼠标点击同一通路）。
  灰色「未解锁」选项只会播报、不会替你点。本作选项形态特殊：是「漂在画面上的一句台词」，多数只有一个、必须选中才能继续。
- 场景热点（`@waitClick`）与 2D 世界眼窗（`WorldScriptTriggerButton`）：出现时自动播报提示、无鼠标悬停直读的本地化描述与同级
  `TextPrinter`（`EyeMessageN`）完整线索文字，数字键 `1`–`9` 直接触发（走游戏内部点击入口，不合成鼠标）。
- 画面调查 / 人物选择悬停描述直读（0.2.0.1）：商店、手机、人物选择、画面调查、地图等界面的按钮焦点移动时，直接读取绑定在 `EventTrigger` 上的 `ITextManager` 本地化描述（`ja` / `en` / `zh`），不模拟鼠标悬停。
- 长文本防截断（0.2.0.1）：超长独白按自然句界分段排队朗读，追加段不打断前句，辅助打印机不打断主台词。
- 多语言画面描述 / 口述影像（0.2.0.1）：参考无障碍电影口述影像实践，关键视觉与调查界面展开时温和插播客观、简练、不剧透的画面描述（自动跟随游戏语言 `zh` / `ja` / `en`，可在配置开关）。
- 界面控件用 `↑`/`↓`（或 `←`/`→`）浏览、`Enter`/`Space` 激活、`Esc` 交还游戏；
  **没有模式键**，界面一出现就能操作（0.2.0.0 起；旧版「先按 `Ctrl+Alt+Shift+R`」默认关闭，仅作配置兜底）。
- 重读：`Backspace` 重读上一次播报（台词 / 选项列表 / 场景热点 / 世界眼窗统一走同一条重读缓冲区）。
- 语音后端按 `Tolk` → `NVDA` → `争渡读屏（ZDSR）` → `SAPI` 逐级降级；
  按 `F9` 可以在**当前可用**的后端之间循环切换（也可在配置里钉死某一个后端），详见
  [语音后端与切换快捷键](#语音后端与切换快捷键)。

**平台**：Windows x64。游戏是 64 位进程，所以 BepInEx 与 `nvdaControllerClient.dll` 都必须是 64 位。

## 交互形态判定摘要（第 0 条纪律）

完整判定见 [`docs/交互形态判定.md`](docs/交互形态判定.md)（随仓库入库；判定口径是
「只看游戏自己读不读、写不写某个东西」，不是「补丁想不想用」）。

- **结论：B 类为主，C 类兜底—— 所有 uGUI / Naninovel `CustomUI` 走无模式原生 `EventSystem` 焦点补全与朗读，
  仅非 uGUI 的 2D 世界碰撞体（`@waitClick` 场景热点 47 处、`WorldScriptTriggerButton` 眼窗 54 处）直接调用游戏内部点击入口。**
  游戏本身有原生 `EventSystem` 与 `UIButtonFocusNoise : ISelectHandler`；`NativeFocus` 把焦点直接写回
  `EventSystem.SetSelectedGameObject`，激活时触发 `Button.onClick` / `ExecuteEvents.submitHandler`，键盘当前项与游戏视觉高亮、原生焦点音效完全同步。
- **0.2.0.0 起没有模式键**：界面出现即可用方向键浏览，默认关闭旧的 `Ctrl+Alt+Shift+R` 导航模式
  （`MenuNav = false`，X1/X9 已移除）；零自绘 UI（X5 无）；零合成鼠标/键盘输入（X6 无）。
- **特殊界面补全**：蜘蛛网主枢纽（`SpiderUI` 5 个角色节点）、透明图调查按钮（`AlphaHitTestButton` / `Sister_CG1_SearchBad` 等）、
  读心输入框（`HiyakawaInputUI`，自动聚焦 `TMP_InputField` 并在输入态让渡按键）、退出按钮二次确认（`ExitButton`，任意非回车键取消）均已纳入无模式原生焦点。
- **2026-12-25 实机自动化 E2E（零焦点）**：
  - 全流程一周目实机 E2E（v0.1.0.3 基准）：纯通过模组走通 85 个剧本、2,718+ 句台词、全部 5 条角色线、47 处热点、14 处世界眼窗、读心输入与片尾回标题，0 处英文对象名或通用「面板」漏出。
  - 无模式冒烟 E2E（v0.2.0.0）：零模式键按压通过标题焦点、退出二次确认与取消、进正片、台词朗读与 `Backspace` 重读；游戏目录按 SHA256 完整还原。
  - **注**：以上均为独立桌面 + 静音 NVDA 桩的零焦点自动化实机验证，**人工真读屏盲测仍待补做**。
- **遗留缺陷清单**（与 `docs/交互形态判定.md` §5、`docs/project_status.md` §5 保持一致）：
  2D 场景热点与世界眼窗因无 uGUI 控件模型需按数字键 `1`–`9`；纯图调查热点无内置文字，使用诚实的中文位置/序号标签；
  选项 / 世界物件 / `CustomUI` 可见性刷新因引擎未公开事件保留 0.15s–0.6s 低频轮询；旧 `UiNav` 模块仍保留在代码中但默认关闭；人工真读屏盲测与争渡真实出声未实机验收。

## 安装（仅限正版玩家）

安装 = **解压覆盖到游戏根目录**。补丁由 BepInEx 在运行时挂载，**不修改任何游戏文件**。

步骤：

1. 关闭游戏。
2. 到 GitHub Releases 下载发布包（`SisterOtherParanoiaA11y-<版本>.zip`，约 1 MB），解压。
3. 把压缩包内的全部文件拷进游戏根目录（有 `SisterOtherParanoia.exe` 的那一层）：

```
<游戏目录>\winhttp.dll                             ← UnityDoorstop 4.5.0（随发布包含）
<游戏目录>\doorstop_config.ini                     ← Doorstop 配置
<游戏目录>\.doorstop_version
<游戏目录>\nvdaControllerClient.dll                ← NV Access 官方 x64 版（随发布包含）
<游戏目录>\BepInEx\core\...                        ← BepInEx 5.4.23.5 运行时
<游戏目录>\BepInEx\plugins\SisterOtherParanoiaA11y.dll
<游戏目录>\BepInEx\plugins\nvdaControllerClient.dll
```

4. 启动游戏（NVDA 建议在游戏启动前打开）。读屏软件应当念出启动提示；如果没听到，先看压缩包内的 `常见问题.md` 与 `安装说明.md`。

发布包在 GitHub Releases 里（`SisterOtherParanoiaA11y-<版本>.zip`），含 BepInEx 5 运行时、插件本体、NVDA Controller Client 与第三方许可证。**包里不含任何游戏文件。**

## 还原

删掉游戏根目录下的 `winhttp.dll`、`doorstop_config.ini`、`.doorstop_version`、`nvdaControllerClient.dll` 与 `BepInEx\` 文件夹即可恢复原样。
补丁不修改任何游戏文件，不碰存档，**不会留下任何残留**。

## 主要快捷键

> **本补丁不改变游戏本身的键盘行为。** 下面列游戏原生键、朗读侧热键与界面操作；
> 界面操作没有模式键，界面一出现就能用。

| 键 | 作用 | 归属 |
|---|---|---|
| `Space` / `Enter` | 推进剧情 / 确认（游戏原生）；可交互界面打开时用于激活当前原生焦点控件 | 游戏 / 补丁 |
| 按住 `Ctrl` | 快进；松手停下来时补念当前句 | 游戏（补丁只补念当前句） |
| `Tab` | 界面切换（游戏原生占用，补丁不抢） | 游戏 |
| `Backspace` | 重读上一次播报（台词 / 选项列表 / 场景热点 / 世界眼窗） | 补丁 |
| `1`–`9` | 选项 / `@waitClick` 场景热点 / 2D 世界眼窗：触发对应编号项 | 补丁 |
| `F9` | 循环切换语音后端（自动 → Tolk → NVDA → 争渡 → SAPI），念出结果 | 补丁 |

**游戏原生占用键**：`Space`、`Enter`、按住 `Ctrl`、`Tab`、鼠标（移动 / 左键 / 滚轮）、`F12`（Steam 截图）。补丁**不抢这些键**，也不把它们拿来当重读键。

### 界面操作（没有模式键）

> 界面一出现，方向键就能逐项浏览。0.2.0.0 起默认走 `NativeFocus` 无模式原生焦点；
> 旧版 `Ctrl+Alt+Shift+R` 导航模式默认关闭（仅在配置手动开启 `MenuNav` 时生效）。

| 键 | 作用 |
|---|---|
| `↑` `↓` | 上一项 / 下一项，写入游戏原生 `EventSystem` 焦点并朗读；首尾循环 |
| `←` `→` | 选中滑条时调整数值；非滑条时切换上一项 / 下一项 |
| `Enter` / `Space` | 激活当前焦点控件；普通剧情期间交给游戏推进剧情 |
| `Home` / `End` | 跳到第一项 / 最后一项 |
| `Esc` | 不拦截，交还游戏（退出二次确认中按任意非回车/空格键取消确认） |
| `Backspace` | 重读上一次播报（输入框编辑状态下让渡给输入框） |

### 语音后端与切换快捷键

补丁启动时按 `Tolk` → `NVDA` → `争渡读屏（ZDSR）` → `SAPI` 的顺序找后端，
找到一个就用；任一级失败都只降级，不报错、不中止。

- **争渡排在 NVDA 之后、SAPI 之前**：原来用 Tolk/NVDA 的机器行为完全不变，只装争渡的机器才落到这一级。
  争渡 DLL **不随包分发**，只在运行时从玩家本机已安装的争渡目录加载。
- `F9` = 循环切换：**自动** → `Tolk` → `NVDA` → `争渡` → `SAPI` → 回到**自动**。
  **当前不可用的后端会被跳过**，并在播报里说明跳过了哪些；结果用**新后端**念出来。
- 也可在 BepInEx 配置文件 `BepInEx\config\sop.a11y.reader.cfg` 中修改重读键、语音后端等选项；
  注意：**在配置里钉死某一个后端时，若该后端不可用不会自动回退**（排查用）。

## 已知问题 / 注意事项

- **本补丁不改变游戏本身的键盘行为**：`Space` / `Enter` / 按住 `Ctrl` / `Tab` / 鼠标等
  游戏原生键照旧由游戏处理；补丁只新增朗读侧热键（`Backspace`、`1`–`9`、`F9`）
  与无模式键的原生焦点操作（`↑`/`↓`/`←`/`→`/`Enter`，见上文）。
- **尚未完成人工真读屏盲测**：0.2.0.0 已完成全套静态验证、166 条单元测试、零焦点一周目全流程 E2E（v0.1.0.3 基准）与无模式冒烟 E2E，
  但**还没有由玩家用真实 NVDA / 争渡读屏逐项走完测试问卷**（见仓库根 `测试问卷.md`）。
- **2D 场景热点与世界眼窗需按数字键 `1`–`9`**：这两类交互在游戏里是 `Collider2D.OnMouseDown` 碰撞体而非 uGUI 控件，没有 `EventSystem` 焦点模型；出现时有明确语音提示与线索文本。
- **纯图调查热点（如手机/场景无文字区域）**：游戏本身仅用透明按钮覆盖 CG 图，没有内置文字，读屏会念出诚实的中文位置/序号标签（如「画面热点 1」）。
- **选项 / 世界物件 / 面板可见性刷新延迟**：因 Naninovel 未公开部分生成事件，保留约 0.15s–0.6s 低频轮询。
- **旧界面导航模块默认关闭**：`UiNav`（`MenuNav`）仅作为配置兜底保留（默认 `false`），普通玩家无需使用。
- **争渡真实出声未实机验证**：本机未在真实游戏进程里验证争渡出声。

## 构建

依赖（脚本自动下载）：.NET 8 SDK、BepInEx 5.4.23.5（win x64）、NVDA Controller Client 2026.2（x64）。

```powershell
cd mod
.\build.ps1 -GameDir "<游戏目录>"
```

一键组装发布 zip（含版本一致性、结构、红线与零自绘自检）：

```powershell
cd mod
.\release.ps1 -GameDir "<游戏目录>"
```

### 测试

无头单元测试（net8.0 控制台工程，直接链接 `TextProc.cs` / `Repeat.cs` / `Hotkey.cs` / `GameLogic.cs`，166/166 通过）：

```powershell
dotnet run --project tests/SisterOtherParanoiaA11y.Tests/SisterOtherParanoiaA11y.Tests.csproj -c Release
```

一键静态验证（不启动游戏、不启动 NVDA、不发声）：

```powershell
pwsh -NoProfile -File tools/verify.ps1 -GameDir "<游戏目录>"
```

实机自动化 E2E（零焦点）：

```powershell
pwsh -NoProfile -File tools/e2e/run_e2e.ps1
```

在游戏进程里用测试插件（`tools/e2e/driver/`）在独立 Windows 桌面（`CreateDesktopW`）运行，
语音换成静音日志桩（`nvdaControllerClient.dll` 同名替换），**不调用** `SetForegroundWindow` / `SendInput` / `keybd_event` / `PostMessage`，不抢焦点、不发声；跑完按 SHA256 还原游戏目录。细节见 `tools/e2e/README.md`。

### 目录结构

```
mod/
  src/SisterOtherParanoiaA11y/
    A11yHost.cs                  L2 契约层：平台层唯一允许引用的宿主，逐作只填值
    Plugin.cs                    逐作入口：配置、契约填充、引擎轮询挂载、数字键 / 重读 / F9 分发
    NativeFocus.cs               L3 无模式原生焦点：EventSystem 焦点补全、朗读、SpiderUI / 透明按钮 / 输入框 / 退出确认
    Reader.cs                    台词朗读（ITextPrinterManager.OnPrintStarted；说话人前缀按配置）
    Choices.cs                   选项轮询 + 数字键选择（IChoiceHandlerActor.HandleChoice）
    Hotspots.cs                  场景热点点击（@waitClick 钩子 + 反射 ClickAdvanceTarget）
    InWorld.cs                   世界眼窗线索文本读取（EyeMessageN）+ 数字键触发（WorldScriptTriggerButton）
    SceneCue.cs                  事件驱动的场景与界面打开提示（@showUI / PlayCreditsMovie）
    GameLogic.cs                 纯逻辑模块（热点/眼窗/对象名映射与过滤，供无头单元测试直接链接）
    TextProc.cs                  文本清洗（ruby 注音、字面 \n、全角空格）
    UiNav.Game.cs                界面标签与面板组中文映射表（供 NativeFocus 与遗留 UiNav 共用）
    UiNav.cs                     L1 平台层：通用导航引擎（来自 Framework，默认关闭）
    Speech.cs / Nvda.cs / Sapi.cs / Zdsr.cs     L1 平台层：语音后端（来自 Framework，不改）
    KeyEdge.cs / Hotkey.cs / Repeat.cs          L1 平台层：按键边沿 / 组合键解析、重读缓冲区（来自 Framework，不改）
  build.ps1                      可复现构建脚本
  release.ps1                    发布 zip 组装与 P6 自检脚本
  package/                       发布包内文档（安装说明.md、常见问题.md）与构建产物
  licenses/                      随包第三方组件许可证原文与 THIRD-PARTY-NOTICES.txt
probe/                           P1 探针插件（场景树转储，不随安装包分发）
tools/                           静态验证、提交前守卫、零焦点 E2E 驱动与脚本
tests/                           无头单元测试（net8.0 控制台工程，166 项断言）
docs/交互形态判定.md              本作第 0 条纪律判定：B 类为主 + C 类兜底 + 逐界面清点 + 遗留缺陷清单
docs/project_status.md           项目状态单入口（模块 / 证据 / 待验证 / 遗留 / 交接）
docs/无障碍补丁流水线.md          流程规范（来自 Framework）
无障碍可行性验证.md                本作 P0 可行性验证（含 §0.1 / §0.2）
测试问卷.md                       本作读屏验收问卷（P4 用）
```

### 模组做了什么

| 功能 | 挂载点 |
|---|---|
| 台词朗读 | `Naninovel.ITextPrinterManager.OnPrintStarted`（公开事件，ilspycmd 反编译实查） |
| 快进补念 | `Naninovel.IScriptPlayer.OnSkip` |
| 场景 / 界面提示 | `Naninovel.IScriptPlayer.OnCommandExecutionStart`（`ShowUI` / `PlayCreditsMovie`） |
| 无模式原生焦点 | `NativeFocus` 收集可见 `CustomUI` 下可交互 `Selectable` → `EventSystem.SetSelectedGameObject` + `Button.onClick` / `ExecuteEvents.submitHandler` |
| 选项轮询 / 选择 | `Naninovel.IChoiceHandlerManager.Actors` + `IChoiceHandlerActor.HandleChoice(id)` |
| 场景热点 | `IScriptPlayer.OnCommandExecutionStart` / `Finish`（`CustomCommands.WaitClick`）+ 反射 `nysec.UI.ClickAdvanceTarget` |
| 世界眼窗 | 读取 `ITextPrinterManager.GetActor("EyeMessageN")` 线索文本 + 反射 `WorldScriptTriggerButton.OnMouseDown` |
| 重读 | 台词 / 选项 / 场景热点 / 世界眼窗播报统一进 L1 `Repeat` 缓冲区，重读键调 `Repeat.Again()` |
| 界面期间防推进 | `Naninovel.IInputManager.ProcessInput = false`（仅在可交互界面打开期间，关闭即按原值恢复） |

本作**没有 Harmony 补丁**：Naninovel 引擎的台词 / 命令全部有公开事件，无需打断方法体。

### 几条踩过的坑（改之前请先读）

- **旧模组代码里的命令类有一半不存在了**：旧版（NVDA 插件方案）钩 `CustomCommands.MindReadingSideUI`，但本作当前版本反编译里**没有这个类**；选项也是 Naninovel 标准 `@choice`（全库 4 处）。写补丁前**必须**以当前版本反编译为准。
- **剧本不在 TextAsset 里**：Naninovel 的剧本是序列化 `ScriptAsset`（MonoBehaviour），文本在 `textMap.idToText` 字段里。
- **`activeInputHandler` 是 Both**：本作 `WaitClick` 用新输入系统、`ClickAdvanceTarget.OnMouseDown` 用 legacy 回调，两条路径并存，补丁使用 legacy `Input.GetKeyDown` 可稳定工作。
- **`WaitClick` 会把 `IInputManager.ProcessInput` 置 false**：补丁在恢复该开关时必须按进入前的原值恢复，不能把游戏自己关掉的输入重新打开。
- **`@waitClick once:true` 软锁**：已点击过的目标会写入 `Clicked_<id>`，热点列表必须过滤已点目标并在命令结束/脚本停止时清空。
- **Unity 6000.0.58f2 的 PlayerSettings**：UnityPy 1.25 读 `globalgamemanagers` 会报长度不匹配，不要浪费时间。

## 如何复现分析

1. 反编译（本作是 Mono，直接反托管 dll）：
   ```powershell
   $env:DOTNET_ROLL_FORWARD="LatestMajor"
   ilspycmd -p -o out "<游戏>\SisterOtherParanoia_Data\Managed\Assembly-CSharp.dll"
   ilspycmd -p -o out2 "<游戏>\SisterOtherParanoia_Data\Managed\Elringus.Naninovel.Runtime.dll"
   ```
2. 剧本统计：扫 `StreamingAssets\aa\StandaloneWindows64\*.bundle` 里的 `ScriptAsset` 结构（统计口径见仓库根的 [`无障碍可行性验证.md`](无障碍可行性验证.md)）。
3. 运行时场景树：装上本仓库的 P1 探针（`probe\`），进游戏后查看 `%TEMP%\` 下的转储。

### 分析笔记与中间产物（**故意不入库**）

- 游戏资源、解包产物、反编译输出、探针转储、运行日志、截图，
  以及**任何剧情文本**：`.gitignore` 里逐类拉黑，见下面的「内容边界」。
- 含台词原文的会话日志与游戏截图**故意不入库**。

---

## 内容边界

本仓库严格遵守一条线：**任何会影响开发商与发行商利益的内容都不入库**。

**入库的**：

- 补丁自己的源码、构建脚本、测试与文档；
- `UiNav.Game.cs` / `GameLogic.cs` —— **控件的功能性中文名称映射**（形如按钮对象名 → 菜单功能名与画面方位标签）。
  这些是界面上给玩家看的控件标签，用途是让读屏念出正确用词而不是英文对象名，不包含任何剧情内容；
- 随发布包分发的第三方组件许可证全文（`mod/licenses/`）。

**不入库的**（`.gitignore` 里逐类拉黑，误敲 `git add .` 也拦得住）：

- 游戏本体与资源、编译出的发布包 `dist/`、下载缓存 `dl/` / `bep_dl/` / `nvda_dl/`；
- 反编译输出 `decompiled/`、剧本导出 `extracted/`；
- 游戏截图 `probe/evidence/*.png` 与含台词的运行日志 `*.log` / `LogOutput.log`；
- 玩家自己的配置 `*.cfg` 与存档备份 `save_backup*/`。

### 做了什么、没做什么

说清楚，免得读者误会：

- **做了**：在正版游戏上反编译托管程序集与跑运行时探针，观察游戏自己的事件、控件与字段；
  用 BepInEx 在运行时挂载本补丁，读取游戏自己的台词事件与界面控件并输出给读屏。
- **没做**：没有破解任何加密；没有修改、替换或再分发任何游戏文件；
  没有绕过任何技术保护措施；没有把任何剧情文本或游戏美术资源带进本仓库。

### 第三方组件

| 组件 | 许可 | 是否随仓库 |
|---|---|---|
| BepInEx 5.4.23.5（含 BepInEx.Harmony / HarmonyX / Mono.Cecil / MonoMod） | MIT | **否**（不在 git 仓库里）；构建时自动下载并随发布包分发，许可证原文在 `mod/licenses/` |
| UnityDoorstop 4.5.0（`winhttp.dll`） | LGPL-2.1 | **否**（不在 git 仓库里）；随 BepInEx 构建并随发布包分发，许可证原文在 `mod/licenses/` |
| NVDA Controller Client 2026.2（`nvdaControllerClient.dll`，x64） | LGPL-2.1 | **否**（不在 git 仓库里）；构建时自动下载并随发布包分发，许可证原文在 `mod/licenses/` |
| Tolk（可选） | LGPL | 否 |
| 争渡读屏 API（`ZDSRAPI_x64.dll`） | 争渡读屏自有许可 | **否**（不入库、也不随发布包分发；仅运行时加载本机已安装版本） |

---

## 合规说明

**《妹妹、他人、妄想症》的著作权属于 HazeDenki。** 本仓库不是他们的项目，
也没有得到他们的授权或背书。下面的说明只是"我们做了什么、没做什么"，
不构成对他们的任何主张。

- 在绝大部分国家和地区，为自己使用而修改你**合法拥有**的软件通常是允许的；
  但把**修改后的软件提供给第三方**，以及**绕过技术保护措施**，
  在绝大部分国家和地区都是**不被允许的**。各国规定不尽相同，请以你所在地的法律为准。
- 本补丁因此**不包含任何游戏资源**，只发布补丁代码、构建脚本与文档；
  安装包中不含游戏本体、不含任何游戏资源，也**不随包分发任何游戏文件**。
- 补丁**不绕过任何技术保护措施**，不修改、不替换、不再分发游戏文件。
  它只是通过 BepInEx 在运行时多加载一个我们自己的插件，并调用游戏自己的原生事件与控件入口。
- 补丁里的标签表是**界面上控件的功能名称**，其中不含任何剧本原文。
  含剧本原文或界面截图的中间产物**不入库，也不随发布包分发**。
- **再次请求：请通过 Steam 购买正版。**
  HazeDenki 的劳动成果值得被正当地支持 ——
  本补丁存在的意义是让更多人**玩得上**，不是替代购买。

---

## 许可

本仓库的**补丁代码与文档**采用 [MIT 许可](LICENSE) 发布；
附加的署名要求、非官方声明与免责条款见 [NOTICE.md](NOTICE.md)。

第三方依赖各自的许可见上表、`mod/licenses/THIRD-PARTY-NOTICES.txt` 与 [NOTICE.md](NOTICE.md)。

简要说明：

- **可自由使用、修改、再分发**（含商用），但须标注出处 —— 本仓库地址与作者
  Nornageste-mh；若你做了修改，须注明「已修改」，不得让人误以为修改版出自原作者。
- **本项目为非官方第三方工具**：本补丁是非官方玩家自制工具，与游戏开发商 HazeDenki、发行商 Serenity Forge 无任何关系，未获其授权或背书。游戏著作权归 HazeDenki 所有，本仓库不含任何游戏资源。
- **按「现状」提供，不承担任何责任**：因使用本软件导致的游戏存档损坏、游戏崩溃、
  账号受限、或与游戏厂商及任何第三方产生的争议与索赔，作者与贡献者均不负责。
  是否使用请自行判断并自担风险。

第三方组件的许可与出处详见 [NOTICE.md](NOTICE.md)。
