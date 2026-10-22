using System;
using System.Collections.Generic;
using TMPro;

namespace SisterOtherParanoiaA11y
{
    // ========================================================================
    // UiNav 逐作区（L1 UiNav.cs 的 partial 扩展；本文件属于 L3，可以改）
    //
    // UiNav.cs（L1）只在这里要两个东西：
    //   1) NameAlias   —— 对象名 → 中文的别名表（控件子树里一个字都没有时才用）
    //   2) InputFieldRoleName(TMP_InputField) —— 输入框的「角色名」
    //
    // v0.1.0.0 状态：**两张表都为空**，等 P1 探针的运行时场景树转储来了再填。
    // 铁律（流水线 §5）：别名表每一条都要有依据（反编译实查或探针转储），
    // 不许凭感觉加。填的时候在下面的注释里写清依据来源。
    // ========================================================================
    internal static partial class UiNav
    {
        /// <summary>
        /// 美术字标签（TMP 里没有文字、文字画在图上）的对象名 → 中文。
        ///
        /// 依据来源（待 P1 探针补全后逐条记录）：
        ///   · 标题 / 菜单按钮对象名 → 运行时场景树转储实查
        ///   · 按钮 → 动作的对应 → 反编译实查（如某按钮 onClick 指向的方法）
        ///
        /// 空表是安全的：UiNav 会退回「TMP 文字 → 对象名」的正常链路
        /// （见 UiNav.cs 的 TextOf）。
        /// </summary>
        private static readonly Dictionary<string, string> NameAlias =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // P1 探针后填写。样例形状（不要照抄，每条要有依据）：
            // { "Start", "开始游戏" },
        };

        /// <summary>
        /// 输入框角色名。本作唯一的自定义输入框是 HiyakawaInputUI（读心输入，
        /// nysec.UI\HiyakawaInputUI.cs 实查：SerializeField variableName 默认
        /// "HiyakawaStrings"，自带 TMP_InputField + OK 按钮）。
        ///
        /// v1：返回 "" —— 让 UiNav 用它自己的回退链（TMP placeholder → 文字 →
        /// 对象名）朗读该输入框；等实机验证 placeholder 是否为空再决定要不要
        /// 在这里加角色名（比如「输入内容」）。
        /// </summary>
        private static string InputFieldRoleName(TMP_InputField inf)
        {
            if (inf == null) return "";
            int id = inf.GetInstanceID();
            string cached;
            if (_inputRoles.TryGetValue(id, out cached)) return cached;
            _inputRoles[id] = "";
            return "";
        }
    }
}
