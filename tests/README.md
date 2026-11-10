# 无头单元测试（不抢焦点）

本目录是《妹妹、他人、妄想症》无障碍补丁的**自动化测试单元**。它的第一约束不是覆盖率，而是：

> **不启动游戏、不启动 NVDA、不发声、不抢焦点。**

因此它测的是**纯逻辑**：把仓库里真实的 `TextProc.cs`、`Repeat.cs`、`Hotkey.cs` 用
`<Compile Include>` 链接进一个 net8.0 控制台工程，配上最小的 Unity / Speech 桩来执行。
测试对象就是 `mod/src/SisterOtherParanoiaA11y/` 下的**同一份文件**，不是副本。

## 运行

```powershell
# 在仓库根
dotnet run --project tests/SisterOtherParanoiaA11y.Tests/SisterOtherParanoiaA11y.Tests.csproj -c Release
```

- 退出码 `0` = 全部通过；`1` = 有失败（可直接作为 CI / `tools/verify.ps1` 的门禁）。
- 不需要游戏、不需要 BepInEx、不需要 NuGet、不需要网络。
- 运行时只会往控制台打印文字，**不会调用任何语音接口**（`Speech` 是记录用的桩）。

## 覆盖范围

| 被测文件 | 层 | 用例要点 |
| --- | --- | --- |
| `TextProc.cs` | L3 文本清洗 | ruby 注音保留为「正文（读音）」、字面 `\n` 两字符、真 CRLF、全角空格折叠、兜底剥标签、说话人 Trim、纯符号行不读 |
| `Repeat.cs` | L1 重读缓冲区 | `Say`/`Note` 的播报与缓冲差异、`Again` 的空缓冲区提示与打断语义、`Push`/`Drop` 的 tag 匹配与「选项消失退回台词」 |
| `Hotkey.cs` | L1 按键解析 | 单键、多修饰键、大小写/空格不敏感、`LeftAlt` 等按「任意一侧」处理、空配置、纯数字、多主键、非规范键名的往返校验 |

## 明确不覆盖（只能实机盲测）

以下内容需要真实 Unity / 游戏进程 / 读屏软件，**不在本目录伪造**：

- `UiNav` 的焦点遍历顺序、菜单朗读内容、退出确认；
- `Reader` / `Choices` / `Hotspots` / `InWorld` 与 Naninovel 事件的真实时序；
- `Speech` 的后端切换与真实发声（NVDA / SAPI / ZDSR）；
- `Hotkey.Down` 的边沿检测（依赖 `Input.GetKeyDown`，桩里固定返回 false）。

这些由 `测试问卷.md` 的盲测项覆盖；能脚本化的静态断言（版本一致性、重读缓冲区 lint、
安装包结构）由 `tools/verify.ps1` 覆盖。

## 桩的边界（诚实说明）

- `Stubs/UnityStubs.cs` 的 `KeyCode` 是 **Unity 枚举的测试子集**，只包含用例与默认配置用到的键。
  因此 `Hotkey` 用例验证的是**解析规则**，不是「Unity 里是否存在这个键」。
- `Input` 一律返回「没按」，所以 `Hotkey.Down` 不测（见上）。
- `Stubs/SpeechStub.cs` 只记录播报文本与「是否打断」，用于断言，不会发声。

## 新增用例

1. 只能链接**不依赖游戏类型/Unity 类型感知**的纯逻辑源码；有 Unity 依赖的文件加进来会让工程编译失败（这是有意的约束，不是缺陷）。
2. 新用例放进独立的 `*Tests.cs`，在 `Program.Main` 里 `Run()`；
   断言用 `Harness.Eq / True / False / Contains / NotContains`，失败不抛异常，最后统一汇总。
3. `Harness` 不提供「跳过」：不想测的用例直接不写，避免出现「永远绿的假测试」。
