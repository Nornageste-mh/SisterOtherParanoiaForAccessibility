using System;
using System.Collections.Generic;

namespace SisterOtherParanoiaA11y
{
    /// <summary>
    /// 逐作层（L3）纯逻辑辅助函数 —— 零 Unity / Naninovel 依赖，
    /// 直接链接进无头单元测试工程（tests/SisterOtherParanoiaA11y.Tests）覆盖。
    /// </summary>
    internal static class GameLogic
    {
        // 热点 id → 中文名（来自全库 11 个 ClickAdvanceTarget 实查，避免念英文 id）
        private static readonly Dictionary<string, string> HotspotLabels =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Bad_Person1", "老人" },
            { "Bad_Person2", "女高中生" },
            { "Bad_Person3", "上班族" },
            { "Bad_Person4", "小孩" },
            { "Dinner", "晚餐" },
            { "Cocoon", "茧" },
            { "Door", "门" },
            { "Door1", "门 1" },
            { "Door2", "门 2" },
        };

        // 交互界面名 → 温和中文提示（来自全库 @showUI 实查）
        private static readonly Dictionary<string, string> InteractiveUiHints =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "SpiderUI", "蜘蛛网，选择章节节点" },
            { "OP_Store", "商店调查画面" },
            { "OP_Store_UI", "商店调查画面" },
            { "Botan_CG1_UI", "画面调查" },
            { "BotanHead1_UI", "画面调查" },
            { "SmartPhone", "手机调查画面" },
            { "SmartPhone_CG_UI", "手机调查画面" },
            { "CircleCG", "人物选择画面" },
            { "Circle_UI", "人物选择画面" },
            { "Tabaco_CG", "画面调查" },
            { "Tabaco_CG_UI", "画面调查" },
            { "Sister_CG1_Search", "画面调查" },
            { "Sister_CG1_SearchBad", "画面调查" },
            { "CG1", "画面调查" },
            { "SisterRoom1_UI", "姐姐的房间调查画面" },
            { "SecretSisterUI1", "隐藏调查画面" },
            { "HiyakawaInputUI", "读心输入界面，请进入导航选择输入框输入文字后点击确定" },
            { "LanguageSelectUI", "语言选择界面" },
            { "MapUI", "地图界面" },
        };

        /// <summary>@waitClick 热点 id 映射为中文名；未收录时原样返回 Trim 后文本。</summary>
        internal static string HotspotLabelOf(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return "热点";
            string mapped;
            if (HotspotLabels.TryGetValue(id.Trim(), out mapped)) return mapped;
            return id.Trim();
        }

        /// <summary>@showUI 名称映射为交互提示语；非交互界面返回空串。</summary>
        internal static string DescribeShowUi(string uiName)
        {
            if (string.IsNullOrWhiteSpace(uiName)) return "";
            string hint;
            return InteractiveUiHints.TryGetValue(uiName.Trim(), out hint) ? hint : "";
        }

        /// <summary>按屏幕归一化坐标（0..1，y 向上增大）给出九宫格方位描述。</summary>
        internal static string PositionHint(float nx, float ny)
        {
            string h = nx < 0.35f ? "左" : (nx > 0.65f ? "右" : "");
            string v = ny > 0.65f ? "上" : (ny < 0.35f ? "下" : "");
            if (h.Length == 0 && v.Length == 0) return "中央";
            if (h.Length > 0 && v.Length > 0) return h + v + "方";
            if (h.Length > 0) return h + "侧";
            return v + "方";
        }

        /// <summary>从 Naninovel PlayScript 的 scriptText 中提取 `@printer <id>` 的打印机名。</summary>
        internal static string ExtractPrinterId(string scriptText)
        {
            if (string.IsNullOrEmpty(scriptText)) return "";
            int idx = scriptText.IndexOf("@printer ", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return "";
            int start = idx + 9;
            while (start < scriptText.Length && scriptText[start] == ' ') start++;
            int end = start;
            while (end < scriptText.Length && !char.IsWhiteSpace(scriptText[end])) end++;
            return end > start ? scriptText.Substring(start, end - start) : "";
        }

        /// <summary>编号型热点：Object1 / Object2 (1) / Person3 / mobm1 / mobg2 → 唯一中文名。</summary>
        internal static string NumberedHotspotLabel(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";

            int num, dup;
            if (TryNameIndex(name, "Object", out num, out dup))
                return dup > 0 ? "画面热点 " + num + " 之 " + (dup + 1) : "画面热点 " + num;
            if (TryNameIndex(name, "Person", out num, out dup))
                return dup > 0 ? "地图人物 " + num + " 之 " + (dup + 1) : "地图人物 " + num;
            if (TryNameIndex(name, "mobm", out num, out dup))
                return dup > 0 ? "男性路人 " + num + " 之 " + (dup + 1) : "男性路人 " + num;
            if (TryNameIndex(name, "mobg", out num, out dup))
                return dup > 0 ? "女性路人 " + num + " 之 " + (dup + 1) : "女性路人 " + num;

            return "";
        }

        private static bool TryNameIndex(string name, string prefix, out int index, out int dupIndex)
        {
            index = 0;
            dupIndex = 0;
            if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
            int i = prefix.Length;
            int start = i;
            while (i < name.Length && name[i] >= '0' && name[i] <= '9') i++;
            if (i == start) return false;
            if (!int.TryParse(name.Substring(start, i - start), out index)) return false;

            int lp = name.IndexOf('(', i);
            int rp = lp >= 0 ? name.IndexOf(')', lp + 1) : -1;
            if (lp >= 0 && rp > lp + 1)
            {
                int.TryParse(name.Substring(lp + 1, rp - lp - 1).Trim(), out dupIndex);
            }
            return true;
        }
    }
}
