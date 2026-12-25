# SisterOtherParanoiaForAccessibility

> 《妹妹、他人、妄想症》（Sister Other Paranoia，HazeDenki）的读屏无障碍补丁。
> 平台层与契约层来自 [A11yFramework](https://github.com/Nornageste-mh/Framework)。

## 说明

给视障玩家用的读屏补丁（BepInEx 插件），本作是 **Naninovel 引擎**（Elringus 版）的视觉小说：

- **台词朗读**：Naninovel 打印机的每一行台词自动朗读，可带说话人前缀（旁白无前缀）。
  本作全库 107 个剧本、3227 行台词，**没有配音**（剧本里没有配音命令，P0 全库扫描实查），所以全部台词都靠这个通路。
- **选项朗读 + 数字键选择**：出现选项时一次念完并编号；数字键 `1`-`9` 直接选中（走 Naninovel 自己的 `IChoiceHandlerActor.HandleChoice`，与鼠标点击同一通路）。灰色「未解锁」选项只会播报、不会替你点。**本作选项形态特殊**（P0 全库实查）：选项是「漂在画面上的一句台词」，多数只有一个、必须选中才能继续；全库仅 4 处 `@choice`（`Dokudami3` 两处二选一、`Dokudami4` / `Igusa4` 各一处单选）。
- **场景热点播报 + 数字键触发**（本作特有形态）：`@waitClick` 等待点击场景物件时播报「等待场景点击」，数字键 `1`-`9` 可直接触发（反射游戏自己的热点注册表，不模拟鼠标）。
- **世界物件播报 + 数字键触发**（v0.1.0.2）：剧情里出现的可点物件（`WorldScriptTriggerButton` 世界脚本触发器、星星、`WorldHoverTrigger` 悬停触发器）会按屏幕位置排好序播报「画面上有 N 个可以点击的地方」，数字键直接触发；触发走游戏自己的 `OnMouseDown` / `TryFireEnter` 入口，不模拟鼠标。
- **无模式原生焦点操作（v0.2.0.0，遵循 Framework 0.2.7.2 第 0 条纪律）**：标题菜单 / 存读档 / 设置 / 确认框 / 蜘蛛网 / 商店 / 手机 / 画面调查 / 读心输入打开时，**无需按任何模式开关键**，直接用方向键移动游戏原生 `EventSystem` 焦点并朗读，回车/空格原生激活；普通剧情期间不拦截输入。旧 `UiNav` 导航模式保留在配置里作为默认关闭的遗留兜底。详见 [`docs/交互形态判定.md`](docs/交互形态判定.md) 与 [`docs/project_status.md`](docs/project_status.md)。
- **快进补念**：快进停下时把停在的那一句补念出来。
- **重读**：`Backspace` 重读上一次播报。台词 / 选项列表 / 场景热点 / 世界物件四类内容都进同一条重读缓冲区：有选项时先念选项，选项消失后自动退回台词；台词重读带说话人前缀（旁白无前缀）。
- **语音后端**：`F9` 循环切换 Tolk → NVDA → 争渡 → SAPI（也可在配置里钉死某一个后端）。

### 明确不做

- **限时选择延长**：P0 全库扫描未发现限时选项机制（全库 4 处 `@choice` 都是标准选项），待实机复核；本补丁不会取消任何倒计时（红线：无障碍不许扩大可达范围）。
- **对话历史界面**：旧版（NVDA 插件方案）有，重做版暂未提供。
- **鼠标模拟**：热点触发走游戏内部通路，不 SendInput。
- **不修改任何游戏文件**：BepInEx 运行时挂载。

## 安装（仅限正版玩家）

见 `mod/package/安装说明.md`。要点：把 `mod\package\` 里的全部内容拷进游戏根目录（有 `SisterOtherParanoia.exe` 的那一层），运行一次游戏生成 BepInEx 配置，NVDA 在游戏启动前打开。

## 主要快捷键

| 快捷键 | 功能 |
|---|---|
| `1`-`9` | 选择对应编号的选项；等待场景点击时触发对应热点；画面上有可点物件时触发对应物件 |
| `Backspace` | 重读上一次播报（台词 / 选项 / 场景热点 / 世界物件） |
| `F9` | 循环切换语音后端 |
| `↑` `↓` | 界面内直接切换上一项 / 下一项（无模式开关，走游戏原生焦点） |
| `←` `→` | 调整滑条（非滑条时切换上下项） |
| `回车` / `空格` | 界面内激活当前焦点控件；普通剧情期间交给游戏推进剧情 |
| `Home` / `End` | 第一项 / 最后一项 |
| `Ctrl+Alt+Shift+R` | （遗留，默认关闭）仅在配置手动开启「遗留菜单导航模式（UiNav）」时进出独立导航模式 |

重读键本身也可在配置里改。**游戏原生占用的键**：Naninovel 默认以空格 / 回车 / 鼠标左键推进剧情、Ctrl 快进（本作实机值**尚未实机确认**，待 P1 探针复核后补全本表）。重读键默认 `Backspace`，游戏原生未见占用；换键前请先看这一行。

## 已知问题 / 注意事项

- **尚未实机复测**：0.1.0.2 已完成构建 + 无头单元测试 + 静态自检，但**还没有在装有读屏的实机上跑过完整测试问卷**（见仓库根 `测试问卷.md`）。发布前必须补测，尤其回归一节（关掉补丁时游戏本身行为不变）。
- 界面导航的控件标签：四个逐作钩子（`GameTextIsNoise` / `GameLabelOf` / `GameGroupName` / `GameGroupPriority`）已全部填实；`UiNav.Game.cs` 现有 74 条对象名→中文、38 条面板组名、24 条组排序权重（合计约 136 条），没收录的一律按「位置 + 序号」兜底，不会再念标识符。清单来自开发者对 Addressables UI 预制体的本地调查（产物不入库）。仍存在的限制：TMP_Dropdown / Scrollbar 这类控件 L1 会在标签后追加类型名后缀（契约层没有改写后缀的钩子，L1 冻结不改）。
- 选项朗读是**轮询**实现（Naninovel 没有选项变化事件，每帧对比去重）：理论上最快一帧内播报，实机表现待验证。
- 导航模式期间会暂停 Naninovel 输入（防空格误推进）；若恰好此时场景在等 `@waitClick`，退出导航模式后游戏输入立即恢复，不影响点击。
- 场景热点数字键触发与选项数字键共用 `1`-`9`：二者同时存在时**选项优先**（实际脚本中两者不会同时出现，`@waitClick` 不出现在选项等待期）。

## 构建

```powershell
cd mod
.\build.ps1 -GameDir "<游戏目录>"
```

依赖（脚本自动下载）：BepInEx 5.4.23.5、NVDA Controller Client（x64）。

### 测试

```powershell
dotnet run --project tests/SisterOtherParanoiaA11y.Tests/SisterOtherParanoiaA11y.Tests.csproj -c Release
```

无头单元测试（net8.0 控制台工程）直接链接真实的 `TextProc.cs` / `Repeat.cs` / `Hotkey.cs`，覆盖文本清洗、重读缓冲区与按键解析；Unity / 语音用桩替代。**不覆盖** UiNav / Reader / Choices / Hotspots / InWorld 的时序与真实发声，那些只能靠实机测试问卷。退出码 0 = 全过，1 = 有失败。

一键静态验证：

```powershell
pwsh -NoProfile -File tools/verify.ps1
```

不启动游戏、不启动 NVDA、不发声，跑版本一致性（csproj / `BepInPlugin` / CHANGELOG）、重读缓冲区唯一出口（`lint_repeat.ps1`）与上面的无头单元测试；加上 `-GameDir "<游戏目录>"` 再追加 mod 编译与 L1 平台层自检（`compile_check.ps1`，用不引用 `Assembly-CSharp` 的临时工程编译证明平台层无游戏类型依赖）。

实机自动化 E2E（零焦点）：

```powershell
pwsh -NoProfile -File tools/e2e/run_e2e.ps1
```

在游戏进程里用测试插件（`tools/e2e/driver/`）伪造 `UnityEngine.Input` 的读取、用 Naninovel
`IInputSampler.Activate()` 推进剧情；游戏跑在脚本用 `CreateDesktopW` 新建的独立 Windows 桌面上，
语音换成静音日志桩（`nvdaControllerClient.dll` 同名替换，模组以为 NVDA 在跑，实际只写日志）。
**不调用** `SetForegroundWindow` / `SendInput` / `keybd_event` / `PostMessage`，不抢焦点、不发声；
跑完按 SHA256 还原游戏目录。覆盖启动提示、菜单导航、退出确认与取消、开始游戏、剧情台词、重读、
选项播报与数字选择、场景热点播报与数字键失败提示；`-TestBackend` 可额外测 F9（会把语音后端切到本机其它读屏，默认不测）。真实剧情里点中场景热点的成功路径仍未覆盖。
细节见 `tools/e2e/README.md`。
### 目录结构

```
mod/
  src/SisterOtherParanoiaA11y/
    A11yHost.cs                  L2 契约层：平台层唯一允许引用的宿主，逐作只填值
    Plugin.cs                    逐作入口：配置、契约填充、引擎轮询挂载、数字键 / 重读 / F9 分发
    Reader.cs                    台词朗读（ITextPrinterManager.OnPrintStarted；说话人前缀按配置）
    Choices.cs                   选项轮询 + 数字键选择（IChoiceHandlerActor.HandleChoice）
    Hotspots.cs                  场景热点点击（@waitClick 钩子 + 反射 ClickAdvanceTarget）
    InWorld.cs                   世界物件播报 + 数字键触发（WorldScriptTriggerButton / 星星 / WorldHoverTrigger）
    TextProc.cs                  文本清洗（ruby 注音、字面 \n、全角空格）
    UiNav.Game.cs                界面导航逐作区：四个标签钩子 + 约 136 条别名 / 组名 / 组权重
    UiNav.cs                     L1 平台层：通用导航引擎（来自 Framework，不改）
    Speech.cs / Nvda.cs / Sapi.cs / Zdsr.cs     L1 平台层：语音后端（来自 Framework，不改）
    KeyEdge.cs / Hotkey.cs / Repeat.cs          L1 平台层：按键边沿 / 组合键解析、重读缓冲区（来自 Framework，不改）
  build.ps1                      可复现构建脚本
  package/                       安装包产物（build.ps1 生成）
probe/                           P1 探针插件（场景树转储，不随安装包分发）
tools/                           构建 / 提交前守卫脚本
tests/                           无头单元测试（net8.0 控制台工程）
docs/无障碍补丁流水线.md          流程规范（来自 Framework）
```

### 模组做了什么（补丁点，全部实查）

| 功能 | 挂载点 |
|---|---|
| 台词朗读 | `Naninovel.ITextPrinterManager.OnPrintStarted`（公开事件，ilspycmd 反编译实查） |
| 快进补念 | `Naninovel.IScriptPlayer.OnSkip` |
| 选项轮询 / 播报 | `Naninovel.IChoiceHandlerManager.Actors` 每帧轮询（旧模组 1.2.0 实机验证过的通路） |
| 数字键选选项 | `Naninovel.IChoiceHandlerActor.HandleChoice(id)`（面板按钮点击的同一条通路） |
| 场景热点 | `IScriptPlayer.OnCommandExecutionStart`（`command is CustomCommands.WaitClick`）+ 反射 `nysec.UI.ClickAdvanceTarget.registry` / `clickedThisFrame`（字段名反编译实查） |
| 世界物件播报 / 触发 | 无挂载点：InWorld 每 0.6 秒扫描 `WorldScriptTriggerButton` / `StarClickHandler` / `WorldHoverTrigger`；数字键触发时反射私有 `OnMouseDown` / `TryFireEnter` |
| 重读 | 无挂载点：台词 / 选项 / 场景热点 / 世界物件播报统一进 L1 `Repeat` 缓冲区，重读键调 `Repeat.Again()` |
| 界面导航 | 无挂载点：UiNav 每帧扫描 uGUI `Selectable` |
| 导航时暂停游戏输入 | `Naninovel.IInputManager.ProcessInput = false`（只在导航模式期间） |

本作**没有 Harmony 补丁**：与旧作（需要 Harmony 打断对话命令执行器）不同，Naninovel 引擎的台词 / 选项 / 命令全部有公开事件。

### 几条踩过的坑（改之前请先读）

1. **旧模组代码里的命令类有一半不存在了**：旧版（NVDA 插件方案）钩 `CustomCommands.MindReadingSideUI`，但本作当前版本反编译里**没有这个类**（可能改名 / 移除）；选项也不是 `ChoiceCommand`，而是 Naninovel 标准 `@choice`（全库 4 处）。写补丁前**必须**以当前版本反编译为准，旧代码只能当思路。
2. **剧本不在 TextAsset 里**：用 UnityPy 扫 Addressables bundle 找剧本文本（旧工具思路）会一无所获——Naninovel 的剧本是序列化 ScriptAsset（MonoBehaviour），文本在 `textMap.idToText` 字段里。
3. **`activeInputHandler` 是 Both**：本作 `WaitClick` 用 `Mouse.current`（新输入系统）、`ClickAdvanceTarget.OnMouseDown` 用 legacy 回调，两条路径并存证明游戏同时启用两套输入——所以本补丁可以放心使用 legacy `Input.GetKeyDown`（Framework 平台层的按键检测方式）。
4. **`WaitClick` 会把 `IInputManager.ProcessInput` 置 false**：补丁在恢复这个开关时要小心，别把游戏自己关掉的输入打开（见 `Plugin.UpdateInputBlock` 的注释）。
5. **Unity 6000.0.58f2 的 PlayerSettings 读不了**：UnityPy 1.25 读 globalgamemanagers 报 `Expected to read 928 bytes, but only read 924 bytes`，别在这上面浪费时间。

## 如何复现分析

1. 反编译（本作是 Mono，直接反托管 dll）：
   ```powershell
   $env:DOTNET_ROLL_FORWARD="LatestMajor"   # 本机只有 .NET 8 运行时
   ilspycmd -p -o out "<游戏>\SisterOtherParanoia_Data\Managed\Assembly-CSharp.dll"
   ilspycmd -p -o out2 "<游戏>\SisterOtherParanoia_Data\Managed\Elringus.Naninovel.Runtime.dll"
   ```
2. 剧本统计：UnityPy 扫 `StreamingAssets\aa\StandaloneWindows64\*.bundle`，找 MonoBehaviour 里 path/textMap 结构（统计口径与脚本样本形状见仓库根的 [`无障碍可行性验证.md`](无障碍可行性验证.md)）。
3. 运行时场景树：装上本仓库的 P1 探针（`probe\`），进游戏后查看 `%TEMP%\` 下的转储。

## 合规说明

- 本仓库**不含**任何游戏资源、剧本原文、反编译产物（IP 红线）。
- 仅支持正版玩家；补丁不修改游戏文件。
- 第三方二进制的许可证全文在仓库 `mod/licenses/`（安装包内为 `licenses/`）；组件清单、来源与版本见 `mod/licenses/THIRD-PARTY-NOTICES.txt`（包内同名文件）。其中 BepInEx 5 为 MIT、NVDA Controller Client 为 LGPL-2.1。

## 许可

代码以 MIT 许可发布；详见仓库 `LICENSE`、`NOTICE.md`，以及 `mod/licenses/THIRD-PARTY-NOTICES.txt`。
