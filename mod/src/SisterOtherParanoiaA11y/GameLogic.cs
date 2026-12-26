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

        /// <summary>
        /// 从 Naninovel PlayScript 的 scriptText 中提取 `@print {KeyName}` 的本地化 ManagedText 键名
        /// （如 `@print {T_SmartPhone_1} if:{arg}` → `"T_SmartPhone_1"`）。
        /// 供无鼠标悬停直读选择/调查项描述使用。
        /// </summary>
        internal static string ExtractPrintTextKey(string scriptText)
        {
            if (string.IsNullOrEmpty(scriptText)) return "";
            int searchFrom = 0;
            while (searchFrom < scriptText.Length)
            {
                int idx = scriptText.IndexOf("@print", searchFrom, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) return "";
                int after = idx + 6;
                if (after < scriptText.Length && !char.IsWhiteSpace(scriptText[after]))
                {
                    searchFrom = after;
                    continue;
                }
                int lineEnd = scriptText.IndexOf('\n', after);
                if (lineEnd < 0) lineEnd = scriptText.Length;
                int lb = scriptText.IndexOf('{', after);
                if (lb >= 0 && lb < lineEnd)
                {
                    int rb = scriptText.IndexOf('}', lb + 1);
                    if (rb > lb + 1 && rb < lineEnd)
                    {
                        string key = scriptText.Substring(lb + 1, rb - lb - 1).Trim();
                        if (key.Length > 0 && !key.Equals("arg", StringComparison.OrdinalIgnoreCase))
                            return key;
                    }
                }
                searchFrom = lineEnd + 1;
            }
            return "";
        }

        /// <summary>
        /// 将过长文本按自然句界拆分为适合读屏分段排队朗读的若干段，避免争渡 ZDSRAPI / 部分 TTS
        /// 引擎对单次超长字符串（如 400+ 字独白）发生截断。保证不丢失任何非空白字符。
        /// </summary>
        internal static List<string> SplitSpeechChunks(string text, int maxLen = 140)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(text)) return result;
            string s = text.Trim();
            if (maxLen < 20) maxLen = 20;
            if (s.Length <= maxLen)
            {
                result.Add(s);
                return result;
            }

            int pos = 0;
            while (pos < s.Length)
            {
                while (pos < s.Length && char.IsWhiteSpace(s[pos])) pos++;
                if (pos >= s.Length) break;

                int remaining = s.Length - pos;
                if (remaining <= maxLen)
                {
                    string tail = s.Substring(pos).Trim();
                    if (tail.Length > 0) result.Add(tail);
                    break;
                }

                int limit = pos + maxLen;
                int cut = FindBreakIndex(s, pos, limit);
                string chunk = s.Substring(pos, cut - pos).Trim();
                if (chunk.Length > 0) result.Add(chunk);
                pos = cut;
            }
            return result;
        }

        private static int FindBreakIndex(string s, int start, int limit)
        {
            int minCut = start + (limit - start) / 3;
            // 1) 优先在句末强标点后切分
            for (int i = limit - 1; i >= minCut; i--)
            {
                char c = s[i];
                if (c == '。' || c == '！' || c == '？' || c == '；' || c == '\n'
                    || ((c == '.' || c == '!' || c == '?' || c == ';') && (i + 1 >= s.Length || char.IsWhiteSpace(s[i + 1]))))
                {
                    return i + 1;
                }
            }
            // 2) 次选逗号 / 顿号 / 冒号 / 括号闭合
            for (int i = limit - 1; i >= minCut; i--)
            {
                char c = s[i];
                if (c == '，' || c == '、' || c == '：' || c == '」' || c == '』' || c == '”' || c == '）'
                    || c == ',' || c == ':')
                {
                    return i + 1;
                }
            }
            // 3) 英文等按空格切分，避免截断单词
            for (int i = limit - 1; i >= minCut; i--)
            {
                if (char.IsWhiteSpace(s[i])) return i + 1;
            }
            // 4) 无标点超长连续串：在 limit 处硬切
            return limit;
        }

        /// <summary>规范化 Naninovel 语言标签（ja / en / zh）为三语之一。</summary>
        internal static string NormalizeLocale(string locale)
        {
            if (string.IsNullOrWhiteSpace(locale)) return "zh";
            string l = locale.Trim().ToLowerInvariant();
            if (l.StartsWith("ja")) return "ja";
            if (l.StartsWith("en")) return "en";
            if (l.StartsWith("zh")) return "zh";
            return "en";
        }

        /// <summary>是否为不应打断主剧情台词的辅助打印机（PopupMessage / EyeMessage*）。</summary>
        internal static bool IsAuxPrinter(string printerId)
        {
            if (string.IsNullOrWhiteSpace(printerId)) return false;
            return printerId.StartsWith("PopupMessage", StringComparison.OrdinalIgnoreCase)
                || printerId.StartsWith("EyeMessage", StringComparison.OrdinalIgnoreCase);
        }

        // 口述影像（Audio Description）多语言画面描述表：参考无障碍电影讲述人实践，
        // 客观、简练、不剧透、不抢台词，严格覆盖本作实查的三种语言（zh / ja / en）。
        private static readonly Dictionary<string, string[]> SceneAudioDescriptions =
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            // value = { zh, ja, en }
            { "SpiderUI", new[] {
                "【画面】漆黑空间中垂落着蛛网般的细线，不同角色对应的节点悬在网端。",
                "【画面】暗い空間に蜘蛛の糸のような線が張り巡らされ、各人物の節点が吊り下がっています。",
                "[Visual] Fine spiderweb threads stretch across a dark space, with character nodes suspended along the web."
            }},
            { "OP_Store", new[] {
                "【画面】便利店一角，货架与柜台间站着几名顾客，移动焦点可听取各人物细节。",
                "【画面】コンビニの一角。棚とカウンターの間に数人の客が立っており、フォーカスを動かすと各人物の詳細が分かります。",
                "[Visual] Inside a convenience store; several customers stand near the shelves and counter. Move focus to inspect each person."
            }},
            { "OP_Store_UI", new[] {
                "【画面】便利店一角，货架与柜台间站着几名顾客，移动焦点可听取各人物细节。",
                "【画面】コンビニの一角。棚とカウンターの間に数人の客が立っており、フォーカスを動かすと各人物の詳細が分かります。",
                "[Visual] Inside a convenience store; several customers stand near the shelves and counter. Move focus to inspect each person."
            }},
            { "SmartPhone", new[] {
                "【画面】特写呈现智能手机屏幕，画面上分布着多个可查看的条目区域。",
                "【画面】スマートフォンの画面が大きく映し出され、確認できる項目が並んでいます。",
                "[Visual] A close-up of a smartphone screen displaying several inspectable items."
            }},
            { "SmartPhone_CG_UI", new[] {
                "【画面】特写呈现智能手机屏幕，画面上分布着多个可查看的条目区域。",
                "【画面】スマートフォンの画面が大きく映し出され、確認できる項目が並んでいます。",
                "[Visual] A close-up of a smartphone screen displaying several inspectable items."
            }},
            { "CircleCG", new[] {
                "【画面】画面中聚集着几名人物的身影，在他们之间切换焦点可听取各自特征。",
                "【画面】複数の人物が並んだ光景です。フォーカスを動かして各人物の様子を確認できます。",
                "[Visual] Several people are gathered in the scene. Move focus between them to hear details about each person."
            }},
            { "Circle_UI", new[] {
                "【画面】画面中聚集着几名人物的身影，在他们之间切换焦点可听取各自特征。",
                "【画面】複数の人物が並んだ光景です。フォーカスを動かして各人物の様子を確認できます。",
                "[Visual] Several people are gathered in the scene. Move focus between them to hear details about each person."
            }},
            { "Botan_CG1_UI", new[] {
                "【画面】近距离人物特写画面，可移动焦点查看不同部位的细节。",
                "【画面】人物のクローズアップ画面です。フォーカスを動かして各部位の細部を確認できます。",
                "[Visual] A close-up portrait with several inspectable details."
            }},
            { "BotanHead1_UI", new[] {
                "【画面】近距离人物头部特写画面，存在可查看的细节区域。",
                "【画面】人物の頭部のクローズアップ画面です。確認できる箇所があります。",
                "[Visual] A close-up portrait of the character's head with an inspectable area."
            }},
            { "BotanHead_UI", new[] {
                "【画面】近距离人物头部特写画面，存在可查看的细节区域。",
                "【画面】人物の頭部のクローズアップ画面です。確認できる箇所があります。",
                "[Visual] A close-up portrait of the character's head with an inspectable area."
            }},
            { "Tabaco_CG", new[] {
                "【画面】香烟与手边物品的特写画面，分布着多个可检查的区域。",
                "【画面】煙草と手元の品々がクローズアップで映され、複数の箇所を確認できます。",
                "[Visual] A close-up of cigarettes and nearby items with several inspectable spots."
            }},
            { "Tabaco_CG_UI", new[] {
                "【画面】香烟与手边物品的特写画面，分布着多个可检查的区域。",
                "【画面】煙草と手元の品々がクローズアップで映され、複数の箇所を確認できます。",
                "[Visual] A close-up of cigarettes and nearby items with several inspectable spots."
            }},
            { "Sister_CG1_Search", new[] {
                "【画面】姐姐的近景特写画面，画面中存在可调查的部位。",
                "【画面】姉のクローズアップ画面です。調べられる箇所があります。",
                "[Visual] A close-up scene of the sister with inspectable areas."
            }},
            { "Sister_CG1_SearchBad", new[] {
                "【画面】姐姐的近景特写画面，画面中存在可调查的部位。",
                "【画面】姉のクローズアップ画面です。調べられる箇所があります。",
                "[Visual] A close-up scene of the sister with inspectable areas."
            }},
            { "Sister_CG1UI", new[] {
                "【画面】姐姐的近景特写画面，画面中存在可调查的部位。",
                "【画面】姉のクローズアップ画面です。調べられる箇所があります。",
                "[Visual] A close-up scene of the sister with inspectable areas."
            }},
            { "CG1", new[] {
                "【画面】近景特写调查画面，可移动焦点查看画面中的目标。",
                "【画面】クローズアップの調査画面です。フォーカスを動かして対象を確認できます。",
                "[Visual] A close-up inspection scene. Move focus to examine the targets."
            }},
            { "SisterRoom1_UI", new[] {
                "【画面】姐姐房间内的全景画面，可移动焦点查看房内物品。",
                "【画面】姉の部屋の中が映っています。フォーカスを動かして室内の物を調べられます。",
                "[Visual] Inside the sister's room; move focus to inspect items around the room."
            }},
            { "SecretSisterUI1", new[] {
                "【画面】光线昏暗的隐藏调查画面，存在可查看的目标。",
                "【画面】薄暗い隠し調査画面です。調べられる対象があります。",
                "[Visual] A dimly lit hidden inspection scene with an inspectable target."
            }},
            { "MapUI", new[] {
                "【画面】街区地图展开在眼前，标注着几名人物所在的位置。",
                "【画面】街の地図が広がり、数人の人物の位置が示されています。",
                "[Visual] A neighborhood map opens showing the locations of several people."
            }},
            { "HiyakawaInputUI", new[] {
                "【画面】画面中央浮现输入栏，等待输入文字并确认。",
                "【画面】画面中央に入力欄が現れ、文字の入力と確定を待っています。",
                "[Visual] An input box appears at the center of the screen, waiting for text entry and confirmation."
            }},
            { "PlayCreditsMovie", new[] {
                "【画面】片尾制作人员名单正在画面上缓缓滚动。",
                "【画面】エンドロールのスタッフクレジットが画面を流れています。",
                "[Visual] The ending staff credits are rolling across the screen."
            }},
            { "EyeWindows", new[] {
                "【画面】空间中浮现出散发微光的眼状窗口。",
                "【画面】空間の中に淡く光る瞳の窓が浮かび上がっています。",
                "[Visual] Faintly glowing eye-shaped windows float in the scene."
            }},
        };

        /// <summary>按当前游戏语言返回对应场景的口述影像（画面描述）；未收录返回空串。</summary>
        internal static string DescribeSceneAudio(string sceneKey, string locale)
        {
            if (string.IsNullOrWhiteSpace(sceneKey)) return "";
            string[] triple;
            if (!SceneAudioDescriptions.TryGetValue(sceneKey.Trim(), out triple) || triple == null || triple.Length < 3)
                return "";
            string lang = NormalizeLocale(locale);
            if (lang == "ja") return triple[1];
            if (lang == "en") return triple[2];
            return triple[0];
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
