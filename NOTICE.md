# 第三方组件与许可声明 / Third-Party Notices

本仓库自身代码（补丁源码、构建脚本与文档）以 **MIT** 许可发布，全文见仓库根目录
[`LICENSE`](LICENSE)。

本补丁随安装包分发若干第三方二进制组件。它们**不受本仓库 MIT 许可授权**，
各自适用其原始许可；完整许可原文随包放在 `licenses\`（仓库内为 `mod\licenses\`），
逐项清单与版权声明见 [`mod/licenses/THIRD-PARTY-NOTICES.txt`](mod/licenses/THIRD-PARTY-NOTICES.txt)。

> 注意：BepInEx **5.x 是 MIT**；只有 BepInEx 6（master 分支）才是 LGPL-2.1。
> 本项目使用的是 BepInEx 5.4.23.5，请勿把 BepInEx 6 的 LGPL 说明套到本包上。

## 随安装包分发的第三方组件

| 组件 | 版本 | 许可 | 权利人 | 随包文件 | 许可原文 |
|---|---|---|---|---|---|
| BepInEx | 5.4.23.5 | MIT | Copyright (c) 2018 Bepis | `BepInEx\core\BepInEx.dll`、`BepInEx.Preloader.dll` | `licenses\MIT-BepInEx.txt` |
| BepInEx.Harmony | 5.4.23.5 内置 | MIT | BepInEx 项目 | `BepInEx\core\BepInEx.Harmony.dll`、`HarmonyXInterop.dll`、`0Harmony20.dll` | `licenses\MIT-BepInEx.Harmony.txt` |
| HarmonyX | 2.9.0 | MIT | Copyright (c) 2020 BepInEx；Copyright (c) 2017 Andreas Pardeike | `BepInEx\core\0Harmony.dll` | `licenses\MIT-HarmonyX.txt`、`licenses\MIT-Harmony.txt` |
| Mono.Cecil | 0.10.4 | MIT | Copyright (c) 2008-2015 Jb Evain；Copyright (c) 2008-2011 Novell, Inc. | `BepInEx\core\Mono.Cecil*.dll` | `licenses\MIT-Mono.Cecil.txt` |
| MonoMod | 22.01.29.01 | MIT | Copyright (c) 2015-2020 0x0ade | `BepInEx\core\MonoMod.RuntimeDetour.dll`、`MonoMod.Utils.dll` | `licenses\MIT-MonoMod.txt` |
| UnityDoorstop | 4.5.0 | LGPL-2.1 | Neighhiola / NeighTools | `winhttp.dll`、`.doorstop_version` | `licenses\LGPL-2.1-UnityDoorstop.txt` |
| NVDA Controller Client | 2026.2 | LGPL-2.1 | NV Access | `nvdaControllerClient.dll`（包根 + `BepInEx\plugins\` 各一份，内容相同） | `licenses\LGPL-2.1.txt` |

以上组件均以**未经修改**的原样二进制形式再分发，本补丁没有静态链接它们，
也没有改动其代码。

## 不随包分发的组件

- **争渡读屏（ZDSR）的 ZDSRAPI**：补丁支持争渡后端，但不在包内分发其 DLL，
  只在运行时从玩家本机已安装的争渡目录加载；未安装时该后端自动不可用，
  补丁回退到 Tolk → NVDA → SAPI 链。
- **游戏本体程序集**（`Assembly-CSharp.dll`、`UnityEngine*.dll`、
  `Elringus.Naninovel.Runtime.dll`、`Naninovel.Common.dll`、`UniTask.dll` 等）：
  仅作为编译期引用，取自玩家本机游戏安装目录，**不随包分发**。
- **.NET SDK / 构建工具**：只在构建期使用，不随包分发。

## LGPL 组件的合规说明

UnityDoorstop 与 NVDA Controller Client 以 LGPL-2.1 授权，随包附完整许可原文，
并在此声明源码获取途径（本补丁未修改它们）：

- UnityDoorstop 4.5.0：<https://github.com/NeighTools/UnityDoorstop/tree/v4.5.0>
- NVDA Controller Client：<https://github.com/nvaccess/nvda>（`extras/controllerClient`、`nvdaHelper/client`）

如上述地址不可访问，可到本项目仓库提 Issue 索取源码副本：
<https://github.com/Nornageste-mh/SisterOtherParanoiaForAccessibility/issues>

你完全可以把这两个 DLL 换成自行编译的版本，本补丁不做任何校验。

## 非官方声明与游戏版权

《妹妹、他人、妄想症》（Sister Other Paranoia）由 **HazeDenki** 开发
（Steam AppID 3641280）。本补丁是**非官方**第三方无障碍辅助项目，
与 HazeDenki 不存在任何隶属、合作、赞助、授权或背书关系；
游戏及其内容的全部权利归 HazeDenki 所有。

本安装包不含任何游戏资源，不修改任何游戏文件。**请通过 Steam 购买正版后再使用本补丁。**

## 维护提示

增删随包第三方组件时，必须同步更新：

1. `mod\licenses\` 下的许可原文（只保留实际随包分发的组件）；
2. `mod\licenses\THIRD-PARTY-NOTICES.txt` 的组件清单与源码获取说明；
3. 本文件 `NOTICE.md` 的表格。

不要重新引入与本作无关的 IL2CPP / BepInEx 6 生态许可证
（Il2CppInterop、Cpp2IL、AssetRipper、Iced、Dobby 等）——本作是 BepInEx 5 插件，
用不到它们，混进来只会让许可声明与随包内容对不上。
