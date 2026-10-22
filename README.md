# SisterOtherParanoiaForAccessibility

> 《妹妹、他人、妄想症》（Sister Other Paranoia，HazeDenki）的读屏无障碍补丁。
> 平台层与契约层来自 [A11yFramework](https://github.com/Nornageste-mh/Framework)。

## 说明

给视障玩家用的读屏补丁（BepInEx 插件），本作是 **Naninovel 引擎**（Elringus 版）的视觉小说：

- **台词朗读**：Naninovel 打印机的每一行台词自动朗读，可带说话人前缀（旁白无前缀）。
  本作全库 107 个剧本、3227 行台词，**没有配音**（剧本里没有配音命令，P0 全库扫描实查），所以全部台词都靠这个通路。
- **选项朗读 + 数字键选择**：出现选项时一次念完并编号；数字键 `1`-`9` 直接选中（走 Naninovel 自己的 `IChoiceHandlerActor.HandleChoice`，与鼠标点击同一通路）。灰色「未解锁」选项只会播报、不会替你点。
- **场景热点播报 + 数字键触发**（本作特有形态）：`@waitClick` 等待点击场景物件时播报「等待场景点击」，数字键 `1`-`9` 可直接触发（反射游戏自己的热点注册表，不模拟鼠标）。
- **世界物件播报 + 数字键触发**（v0.1.0.2）：剧情里出现的可点物件（`WorldScriptTriggerButton` 世界脚本触发器、星星、`WorldHoverTrigger` 悬停触发器）会按屏幕位置排好序播报「画面上有 N 个可以点击的地方」，数字键直接触发；触发走游戏自己的 `OnMouseDown` / `TryFireEnter` 入口，不模拟鼠标。
- **界面导航**：`Ctrl+Alt+Shift+R` 进出导航模式（**不用 Tab**：本作 Tab 被游戏自己的界面切换占用，会互相抢），标题菜单 / 存读档 / 设置等所有 uGUI Selectable 可用键盘操作并被朗读。
- **快进补念**：快进停下时把停在的那一句补念出来。
- **重读**：`Backspace` 重读最近一条台词；有选项时重播选项列表。
- **语音后端**：`F9` 循环切换 Tolk → NVDA → 争渡 → SAPI。

### 明确不做（v0.1.0.0）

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
| `Backspace` | 重读最近一条台词（有选项时重播选项列表） |
| `F9` | 循环切换语音后端 |
| `Ctrl+Alt+Shift+R` | 进入 / 退出界面导航模式（可在配置项「导航模式开关键」里改，**必须用组合键**） |
| `↑` `↓` | 上一项 / 下一项 |
| `←` `→` | 调整滑条 |
| `回车` / `空格` | 导航模式下激活控件；否则交给游戏推进剧情 |
| `Home` / `End` | 第一项 / 最后一项 |

**游戏原生占用的键**：Naninovel 默认以空格 / 回车 / 鼠标左键推进剧情、Ctrl 快进（本作实机值**尚未实机确认**，待 P1 探针复核后补全本表）。重读键默认 `Backspace`，游戏原生未见占用。

## 已知问题 / 注意事项

- **尚未实机复测**：v0.1.0.1 代码已完成并通过编译构建，但**还没有在装有 NVDA 的实机上跑过完整测试问卷**（见 `测试问卷.md`）。发布前必须补上第 8 节（关掉补丁游戏行为不变）。
- 界面导航的控件标签：v0.1.0.0 会念游戏里的英文对象名（「SkipButton」这类），v0.1.0.1 已修复——四个逐作钩子填实，别名表来自 Addressables 里 UI 预制体的静态清单（`对象名 | 控件类型 | 静态文字 | 路径`），没收录的一律按「位置 + 序号」兜底，不会再念标识符。仍存在的限制：TMP_Dropdown / Scrollbar 这类控件 L1 会在标签后追加类型名后缀（契约层没有改写后缀的钩子，L1 冻结不改）。
- 选项朗读是**轮询**实现（Naninovel 没有选项变化事件，每帧对比去重）：理论上最快一帧内播报，实机表现待验证。
- 导航模式期间会暂停 Naninovel 输入（防空格误推进）；若恰好此时场景在等 `@waitClick`，退出导航模式后游戏输入立即恢复，不影响点击。
- 场景热点数字键触发与选项数字键共用 `1`-`9`：二者同时存在时**选项优先**（实际脚本中两者不会同时出现，`@waitClick` 不出现在选项等待期）。

## 构建

```powershell
cd mod
.\build.ps1 -GameDir "<游戏目录>"
```

依赖（脚本自动下载）：BepInEx 5.4.23.5、NVDA Controller Client（x64）。

### 目录结构

```
mod/
  src/SisterOtherParanoiaA11y/   插件源码（平台层 8 个文件整份来自 Framework，不改）
    Plugin.cs                    逐作入口：配置、契约填充、Naninovel 引擎轮询挂载
    Reader.cs                    台词朗读（ITextPrinterManager.OnPrintStarted）
    Choices.cs                   选项轮询 + 数字键选择（IChoiceHandlerActor.HandleChoice）
    Hotspots.cs                  场景热点点击（@waitClick 钩子 + 反射 ClickAdvanceTarget）
    TextProc.cs                  文本清洗（ruby 注音、字面 \n、全角空格）
    UiNav.Game.cs                界面导航的逐作区（别名表，当前为空，待探针）
  build.ps1                      可复现构建脚本
  package/                       安装包产物（build.ps1 生成）
probe/                           P1 探针插件（场景树转储，不随安装包分发）
tools/                           构建 / 提交前守卫脚本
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
2. 剧本统计：UnityPy 扫 `StreamingAssets\aa\StandaloneWindows64\*.bundle`，找 MonoBehaviour 里 path/textMap 结构（脚本样本形状见 `docs/无障碍可行性验证.md`）。
3. 运行时场景树：装上本仓库的 P1 探针（`probe\`），进游戏后查看 `%TEMP%\` 下的转储。

## 合规说明

- 本仓库**不含**任何游戏资源、剧本原文、反编译产物（IP 红线）。
- 仅支持正版玩家；补丁不修改游戏文件。
- 第三方二进制的许可证全文在安装包 `licenses\`（BepInEx=MIT、NVDA Controller Client=LGPL-2.1 等），来源与版本见 `THIRD-PARTY-NOTICES.txt`。

## 许可

代码以 MIT 许可发布；详见仓库 LICENSE 与 `THIRD-PARTY-NOTICES.txt`。
