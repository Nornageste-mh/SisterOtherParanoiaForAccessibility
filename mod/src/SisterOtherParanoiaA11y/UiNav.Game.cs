using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SisterOtherParanoiaA11y
{
    // ========================================================================
    // UiNav 逐作区（L1 UiNav.cs 的 partial 扩展；本文件属于 L3，可以改）
    //
    // 【这一版解决的 UX 缺陷】
    //   v0.1.0.0 把四个逐作钩子全留空，于是界面导航在「控件没有文字」时退回
    //   对象名，念出 SkipButton / Object1 / GrandEnd 这类标识符 —— 实测反馈
    //   「导航控件朗读 ID / 函数名 / 对象名」，非常影响可用性。
    //
    // 【依据来源】开发者本地 UI 调查清单（UnityPy 直接读 Addressables bundle，产物不入库）
    //   里 UI 预制体的 GameObject 层级与静态 TMP 文字（331 个 Button、13 个
    //   InputField、13 个 Slider、23 个 Scrollbar），不是猜的。凡是本文件里
    //   写了中文的对象名，都能在那份清单里查到同名对象。
    //
    // 【四层解析顺序】（UiNav.cs 的 TextOf / InputFieldLabel / GroupName 决定）
    //   1) 控件自己子树有文字 —— 且不是英文 HUD 标签 —— 直接用
    //   2) GameLabelOf(控件)  —— 本文件，按对象名/路径给出中文
    //   3) 同行兄弟文字 + 祖先别名
    //   4) 祖先对象名（跳过样板名）
    // ========================================================================
    internal static partial class UiNav
    {
        // --------------------------------------------------------------------
        // 一、预制体占位文字：念出来毫无意义，直接丢掉
        //
        // 依据：bundle 清单里这些字符串出现在 Button / TipsListItem /
        // ChoiceButton / SceneAssistant 的静态 TMP 上，是模板占位。
        // --------------------------------------------------------------------
        private static readonly HashSet<string> PlaceholderTexts = new HashSet<string>(StringComparer.Ordinal)
        {
            "New Text", "Text", "Button", "Label", "Item", "Empty", "x",
            "Choice text", "Lorem Ipsum", "1. Lorem Ipsum",
            "Play Script Button Prototype", "Copy selected", "Copy all",
            "Copy command", "Default", "Reset", "Rollback", "Select",
            "Deselect", "[ ]", "Id", "\u200b",
        };

        // --------------------------------------------------------------------
        // 二、英文 HUD 标签：游戏画面上确实是英文（美术字），但读屏念英文
        //     对中文玩家等同于噪声 —— 丢掉文字，改由下面的中文表给标签。
        //
        // 依据：bundle 清单静态 TMP 文字实查（ControlPanel/Buttons 十一个
        // 按钮、TitleUI、ConfirmationUI、VariableInputUI、CGGalleryUI）。
        // --------------------------------------------------------------------
        private static readonly HashSet<string> EnglishHudTexts = new HashSet<string>(StringComparer.Ordinal)
        {
            "SKIP", "TITLE", "HIDE", "TIPS", "LOAD", "LOG", "SAVE",
            "SETTINGS", "AUTO", "Q.LOAD", "Q.SAVE", "RETURN", "CLOSE",
            "YES", "NO", "OK", "SUBMIT", "SOUND GALLERY", "EXTERNAL SCRIPTS",
            "Credit", "Sound Gallery", "Save",
        };

        // --------------------------------------------------------------------
        // 三、对象名 → 中文（平表；只看名字就能定的放这里）
        //
        // 依据：开发者本地 UI 调查清单逐行实查（产物不入库）。左侧一律是清单里的真实对象名。
        // --------------------------------------------------------------------
        private static readonly Dictionary<string, string> FlatLabels =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // —— 对话框控制面板（ControlPanel/Buttons/*，十一个按钮）——
            { "SkipButton", "跳过" },
            { "TitleButton", "返回标题" },
            { "HideButton", "隐藏对话框" },
            { "TipsButton", "提示" },
            { "LoadButton", "读取存档" },
            { "LogButton", "对话记录" },
            { "SaveButton", "保存存档" },
            { "SettingsButton", "设置" },
            { "AutoPlayButton", "自动播放" },
            { "QuickLoadButton", "快速读取" },
            { "QuickSaveButton", "快速保存" },

            // —— 通用按钮 ——
            { "ReturnButton", "返回" },
            { "CloseButton", "关闭" },
            { "Close", "关闭" },
            { "ConfirmButton", "确定" },
            { "CancelButton", "取消" },
            { "DeleteSlotButton", "删除这个存档" },
            { "SaveLoadSlot", "存档位" },
            { "SaveLoadSlot (Clone)", "存档位" },
            { "PreviousPageButton", "上一页" },
            { "NextPageButton", "下一页" },

            // —— 标题画面 ——
            { "NewGameButton", "开始新游戏" },
            { "ContinueButton", "继续游戏" },
            { "GalleryButton", "回想画廊" },
            { "SoundGalleryButton", "音乐画廊" },
            { "ExternalScriptsButton", "外部剧本" },
            { "ExitButton", "退出游戏" },
            { "GrandEnd", "大结局" },

            // —— 画廊 / 音乐播放 ——
            { "CreditButton", "制作人员" },
            { "CGVideoViewer", "播放动画" },
            { "CGGallerySlot", "画廊条目" },
            { "ViewerPanel", "查看大图" },
            { "StaffCreditsPanel", "制作人员名单" },
            { "PlayNextButton", "下一首" },
            { "PlayPrevButton", "上一首" },
            { "PlayPauseButton", "播放或暂停" },
            { "ForwardButton", "快进" },
            { "RewindButton", "快退" },
            { "SeekSlider", "播放进度" },
            { "SisterClickArea", "点击姐姐" },
            { "PlayVoiceButton", "播放语音" },

            // —— 提示 / 变量输入 / 选项 ——
            { "TipsListItem", "提示条目" },
            { "ChoiceButton", "选项" },
            { "IgusaChoiceButton", "选项" },
            { "SubmitButton", "确定" },
            { "PlayScriptButton", "播放" },

            // —— 滑条（用途要看所属面板的走下面 SliderRoleByPath）——
            { "OpacitySlider", "面板不透明度" },
            { "AlphaSlider", "不透明度" },
            { "Slider", "滑条" },

            // —— 滚动条 ——
            { "Scrollbar", "滚动条" },
            { "Scrollbar Vertical", "竖向滚动条" },
            { "Scrollbar Horizontal", "横向滚动条" },
            { "Progress", "载入进度" },

            // —— 设置界面的下拉选择（TMP_Dropdown；L1 对这两种类型会追加类型名，
            //    所以标签必须在钩子里给全，见 UiNav.cs:1095）——
            { "ScreenModeDropdown", "画面模式" },
            { "ResolutionDropdown", "分辨率" },
            { "LanguageDropdown", "显示语言" },
            { "VoiceLocaleDropdown", "语音语言" },
            { "SkipModeDropdown", "跳过模式" },
            { "FontSizeDropdown", "字号" },
            { "FrontDropdown", "字体" },

            // —— 输入框（用途看路径）——
            { "Search", "搜索框" },
            { "InputField", "输入框" },
            { "InputField (TMP)", "输入框" },

            // —— CG / 场景热点：名字本身就是英文字面词，直译 ——
            { "Hair", "头发" },
            { "Under", "下方" },
            { "Up", "上方" },
            { "Eye", "眼睛" },
            { "Lip", "嘴唇" },

            // —— 商店三个可点角色（依据：剧本语料里 立ち読み / キャバ / 親父
            //    三个词都出现过，对象名 Tachiyomi / Oyaji / Kyaba 与之对应）——
            { "Tachiyomi", "站着看书的人" },
            { "Oyaji", "大叔" },
            { "Kyaba", "陪酒女郎" },

            // —— 蜘蛛网关系图（SpiderUI）与人物选择 ——
            { "TowerButton", "塔节点" },
            { "Parent", "父母节点" },
            { "ParentLockedFeedback", "父母节点（尚未解锁）" },
            { "hiyakawa", "冷川" },
            { "Igusa", "伊草" },
            { "Botan", "牡丹" },
            { "Dokudami", "鱼腥草" },
        };

        // --------------------------------------------------------------------
        // 四、面板组名（GameGroupName）：Canvas 根对象名 → 中文
        //
        // 依据：开发者本地 UI 调查清单里每个 bundle 的根对象名（CustomFullPrinter /
        //   Dialogue / Fullscreen / Wide / Chat / RashomonPrinter … 都是对话框
        //   预制体变体，功能完全相同），以及 TitleUI / SaveLoadUI / SettingsUI 等。
        // --------------------------------------------------------------------
        private static readonly Dictionary<string, string> GroupLabels =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "CustomFullPrinter", "对话控制面板" },
            { "CustomFullPrinter_Botan3", "对话控制面板" },
            { "CustomFullPrinter_center", "对话控制面板" },
            { "Dialogue", "对话控制面板" },
            { "Fullscreen", "对话控制面板" },
            { "Wide", "对话控制面板" },
            { "Chat", "对话控制面板" },
            { "DropFullPrinter", "对话控制面板" },
            { "RashomonPrinter", "对话控制面板" },
            { "RashomonPrinter2", "对话控制面板" },
            { "CenterFullscreen", "对话控制面板" },
            { "SearchPrinter", "对话控制面板" },

            { "TitleUI", "标题画面" },
            { "SaveLoadUI", "存档界面" },
            { "SettingsUI", "设置界面" },
            { "TipsUI", "提示" },
            { "ConfirmationUI", "确认" },
            { "HiyakawaInputUI", "读心输入" },
            { "VariableInputUI", "变量输入" },
            { "BacklogUI", "对话记录" },
            { "CGGalleryUI", "回想画廊" },
            { "SoundGalleryPanel", "音乐画廊" },
            { "LanguageSelectUI", "语言选择" },
            { "LoadingUI", "载入中" },
            { "MapUI", "地图" },
            { "SpiderUI", "蜘蛛网" },
            { "Circle_UI", "人物选择" },
            { "OP_Store_UI", "商店" },
            { "SisterRoom1_UI", "姐姐的房间" },
            { "Sister_CG1UI", "画面点击" },
            { "Sister_CG1_Search", "画面点击" },
            { "Sister_CG1_SearchBad", "画面点击" },
            { "CG1", "画面点击" },
            { "SecretSisterUI1", "隐藏画面" },
            { "Tabaco_CG_UI", "画面点击" },
            { "Tabaco_CG", "画面点击" },
            { "SmartPhone_CG_UI", "手机" },
            { "SmartPhone", "手机" },
            { "Botan_CG1_UI", "画面点击" },
            { "BotanHead_UI", "画面点击" },
            { "BotanHead1_UI", "画面点击" },
            { "CircleCG", "人物选择" },
            { "OP_Store", "商店" },
            { "SNS", "手机" },
            { "ColorPicker", "取色" },
        };

        // 组排序：确认框 / 读心输入最优先，交互调查面板高于对话控制面板，开发者调试面板最后。
        private static readonly Dictionary<string, int> GroupPriorities =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "ConfirmationUI", 0 },
            { "HiyakawaInputUI", 1 },
            { "LanguageSelectUI", 2 },
            { "ParentLockedFeedback", 8 },
            { "SpiderUI", 5 },
            { "MapUI", 5 },
            { "Circle_UI", 5 },
            { "CircleCG", 5 },
            { "OP_Store_UI", 5 },
            { "OP_Store", 5 },
            { "SisterRoom1_UI", 5 },
            { "SmartPhone_CG_UI", 5 },
            { "SmartPhone", 5 },
            { "Tabaco_CG_UI", 5 },
            { "Tabaco_CG", 5 },
            { "Botan_CG1_UI", 5 },
            { "BotanHead_UI", 5 },
            { "BotanHead1_UI", 5 },
            { "Sister_CG1UI", 5 },
            { "Sister_CG1_Search", 5 },
            { "Sister_CG1_SearchBad", 5 },
            { "CG1", 5 },
            { "SecretSisterUI1", 25 },
            { "CustomFullPrinter", 10 },
            { "CustomFullPrinter_Botan3", 10 },
            { "CustomFullPrinter_center", 10 },
            { "Dialogue", 10 },
            { "Fullscreen", 10 },
            { "Wide", 10 },
            { "Chat", 10 },
            { "DropFullPrinter", 10 },
            { "RashomonPrinter", 10 },
            { "RashomonPrinter2", 10 },
            { "CenterFullscreen", 10 },
            { "SearchPrinter", 10 },
            { "SaveLoadUI", 20 },
            { "SettingsUI", 20 },
            { "TitleUI", 20 },
            { "TipsUI", 30 },
            { "BacklogUI", 30 },
            { "CGGalleryUI", 30 },
            { "SoundGalleryPanel", 30 },
            { "SceneAssistantUI", 900 },
            { "ExternalScriptsUI", 900 },
            { "ScriptNavigatorUI", 900 },
        };

        /// <summary>
        /// 别名表：交给 L1 的「祖先名 → 中文」与「别名命中自身」两条链路。
        /// 内容与 FlatLabels 一致（L1 只读这一个字段）。
        /// </summary>
        private static readonly Dictionary<string, string> NameAlias = FlatLabels;

        // --------------------------------------------------------------------
        // 五、钩子实现
        // --------------------------------------------------------------------

        /// <summary>「这段文字是占位/英文 HUD，别念」。</summary>
        internal static bool GameTextIsNoise(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            string t = s.Trim();
            if (t.Length == 0) return false;
            if (PlaceholderTexts.Contains(t)) return true;
            if (EnglishHudTexts.Contains(t)) return true;

            // 存档槽的「7. Empty」：数字 + Empty，念出来是英文
            if (t.EndsWith(". Empty", StringComparison.Ordinal)) return true;

            return false;
        }

        /// <summary>控件的可读标签（本文件的核心）。</summary>
        internal static string GameLabelOf(Selectable s)
        {
            if (s == null) return "";
            try
            {
                string name = s.gameObject.name;

                // 1) 输入框先按角色判（用途比对象名可靠）
                TMP_InputField inf = s as TMP_InputField;
                if (inf != null)
                {
                    string role = InputFieldRoleName(inf);
                    if (role.Length > 0) return role;
                }

                // 2) 滑条：按所属面板判用途
                Slider sl = s as Slider;
                if (sl != null)
                {
                    string role = SliderRoleByPath(s.transform);
                    if (role.Length > 0) return role;
                }

                // 3) 平表
                string flat;
                if (!string.IsNullOrEmpty(name) && FlatLabels.TryGetValue(name, out flat)) return flat;

                // 4) 编号型热点：Object1 / Person2 / mobm1 …
                string numbered = NumberedHotspotLabel(name);
                if (numbered.Length > 0) return numbered;

                // 5) 没收录的下拉框：至少别念英文标识符
                if (!string.IsNullOrEmpty(name) &&
                    name.EndsWith("Dropdown", StringComparison.OrdinalIgnoreCase))
                    return "下拉选择框";

                // 6) 开发者调试面板里的通用子控件
                string path = PathOfLabel(s.transform, 6);
                if (path.IndexOf("SceneAssistantUI", StringComparison.Ordinal) >= 0 ||
                    path.IndexOf("ExternalScriptsUI", StringComparison.Ordinal) >= 0 ||
                    path.IndexOf("ScriptNavigatorUI", StringComparison.Ordinal) >= 0 ||
                    path.IndexOf("ColorPicker", StringComparison.Ordinal) >= 0)
                {
                    if (inf != null) return "输入框";
                    if (sl != null) return "滑条";
                    if (s is Toggle) return "开关";
                    if (s is Scrollbar) return "滚动条";
                    return "按钮";
                }

                // 7) 最后的兜底：名字还是英文标识符（Botan / Dokudami / Igusa /
                //    PlayPauseButton …）时，按「位置 + 序号」给标签，绝不念标识符。
                //    表现好的名字（已由上表或自身 TMP 文字覆盖）不会走到这里；
                //    名字本身是日文/中文的也原样交给 L1，不做替换。
                if (string.IsNullOrEmpty(name) || IsAsciiOnly(name))
                {
                    string kind = inf != null ? "输入框"
                        : sl != null ? "滑条"
                        : s is Toggle ? "开关"
                        : s is Scrollbar ? "滚动条"
                        : s is Button ? "按钮" : "控件";
                    string group = kind;
                    if (path.IndexOf("SpiderUI", StringComparison.Ordinal) >= 0) group = "关系图节点";
                    else if (path.IndexOf("Circle_UI", StringComparison.Ordinal) >= 0) group = "人物";
                    else if (path.IndexOf("LanguageSelectUI", StringComparison.Ordinal) >= 0) group = "语言按钮";
                    else if (path.IndexOf("OP_Store_UI", StringComparison.Ordinal) >= 0) group = "商店人物";
                    else if (path.IndexOf("SisterRoom1_UI", StringComparison.Ordinal) >= 0) group = "房间物品";

                    int idx = IndexAmongSiblings(s);
                    return idx > 0 ? group + " " + idx : group;
                }
            }
            catch { }
            return "";
        }

        /// <summary>
        /// 在同一个父节点下、按子物体顺序数自己是第几个控件（1 起）。
        /// 只在「名字是英文标识符、表里没有」时才用，用来让同类控件能区分开。
        /// </summary>
        private static int IndexAmongSiblings(Selectable s)
        {
            try
            {
                Transform p = s.transform.parent;
                if (p == null) return 0;
                int n = 0;
                for (int i = 0; i < p.childCount; i++)
                {
                    Selectable child = p.GetChild(i).GetComponent<Selectable>();
                    if (child == null) continue;
                    n++;
                    if (child == s) return n;
                }
            }
            catch { }
            return 0;
        }

        /// <summary>面板组的中文名（同时沿父链向上查 Canvas 根名，避免 Content 等容器退回「面板」）。</summary>
        internal static string GameGroupName(Transform root)
        {
            if (root == null) return "";
            try
            {
                string self = root.gameObject.name;
                // 蜘蛛网 5 个角色节点各自是 SpiderUI 下的直接子物体：带上角色名，
                // 避免「全部 5 组：蜘蛛网 1 项；蜘蛛网 1 项……」分不清谁是谁。
                if (root.parent != null &&
                    string.Equals(root.parent.gameObject.name, "SpiderUI", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(self))
                {
                    string nodeLabel;
                    if (FlatLabels.TryGetValue(self, out nodeLabel))
                        return "蜘蛛网·" + nodeLabel;
                }

                for (Transform cur = root; cur != null; cur = cur.parent)
                {
                    string n = cur.gameObject.name;
                    string label;
                    if (!string.IsNullOrEmpty(n) && GroupLabels.TryGetValue(n, out label)) return label;
                }

                // 未知根：英文名一律换成泛称，日文/中文名原样交给 L1
                if (!string.IsNullOrEmpty(self) && IsAsciiOnly(self)) return "面板";
            }
            catch { }
            return "";
        }

        /// <summary>
        /// 透明/异形热点按钮（AlphaHitTestButton / ScriptTriggerButton）在所属 CustomUI
        /// 可见时跳过中心点射线检测，避免结局画面 Sister_CG1_SearchBad/Object1 因透明
        /// 像素未命中中心射线而被误判为不可见导致卡关。
        /// </summary>
        internal static bool GameBypassRaycast(Selectable s)
        {
            if (s == null || !s.isActiveAndEnabled || !s.interactable) return false;
            try
            {
                if (s.GetComponent<AlphaHitTestButton>() == null &&
                    s.GetComponent<ScriptTriggerButton>() == null)
                    return false;

                var ui = s.GetComponentInParent<Naninovel.UI.CustomUI>();
                if (ui != null && !ui.Visible) return false;

                // 若祖先 CanvasGroup 明确隐藏或不可交互，则不绕过
                var groups = s.GetComponentsInParent<CanvasGroup>(true);
                for (int i = 0; i < groups.Length; i++)
                {
                    if (groups[i] != null && (!groups[i].interactable || groups[i].alpha < 0.05f))
                        return false;
                }
                return true;
            }
            catch { return false; }
        }

        /// <summary>组的排序权重（沿父链查 Canvas 根名）。</summary>
        internal static int GameGroupPriority(Transform root)
        {
            if (root == null) return 100;
            try
            {
                for (Transform cur = root; cur != null; cur = cur.parent)
                {
                    string n = cur.gameObject.name;
                    int p;
                    if (!string.IsNullOrEmpty(n) && GroupPriorities.TryGetValue(n, out p)) return p;
                }
            }
            catch { }
            return 100;
        }

        /// <summary>
        /// 输入框角色名。
        ///
        /// 依据（反编译实查）：
        ///   · nysec.UI\HiyakawaInputUI.cs —— 读心输入，SerializeField
        ///     variableName 默认 "HiyakawaStrings"，自带 TMP_InputField + OK 按钮，
        ///     提交时把文本写进自定义变量；bundle 清单里它的输入框对象名是
        ///     "InputField (TMP)"，父链 HiyakawaInputUI/Content/DialoguePanel。
        ///   · Naninovel 的 VariableInputUI —— 变量输入（剧本 @input 用）。
        /// </summary>
        private static string InputFieldRoleName(TMP_InputField inf)
        {
            if (inf == null) return "";
            int id = inf.GetInstanceID();
            string cached;
            if (_inputRoles.TryGetValue(id, out cached)) return cached;

            string role = "";
            try
            {
                string path = PathOfLabel(inf.transform, 6);
                if (path.IndexOf("HiyakawaInputUI", StringComparison.Ordinal) >= 0)
                    role = "读心输入框";
                else if (path.IndexOf("VariableInputUI", StringComparison.Ordinal) >= 0)
                    role = "变量输入框";
                else if (path.IndexOf("SceneAssistantUI", StringComparison.Ordinal) >= 0)
                    role = "调试输入框";
                else if (path.IndexOf("SearchField", StringComparison.Ordinal) >= 0)
                    role = "搜索框";
            }
            catch { }

            _inputRoles[id] = role;
            return role;
        }

        /// <summary>
        /// 滑条用途：按所属面板名判定。
        /// 依据：bundle 清单 SettingsUI/Content/SoundPanel/{Master,Bgm,Sfx,Voice}VolumePanel/
        /// SettingsSlider、TextPanel/{FontSize,MessageSpeed,AutoDelay}Panel、SoundGalleryPanel 的 SeekSlider。
        /// </summary>
        private static string SliderRoleByPath(Transform t)
        {
            string path = PathOfLabel(t, 6);
            if (path.Length == 0) return "";
            if (path.IndexOf("MasterVolumePanel", StringComparison.Ordinal) >= 0) return "主音量";
            if (path.IndexOf("BgmVolumePanel", StringComparison.Ordinal) >= 0) return "背景音乐音量";
            if (path.IndexOf("SfxVolumePanel", StringComparison.Ordinal) >= 0) return "音效音量";
            if (path.IndexOf("VoiceVolumePanel", StringComparison.Ordinal) >= 0) return "语音音量";
            if (path.IndexOf("MessageSpeedPanel", StringComparison.Ordinal) >= 0) return "文字显示速度";
            if (path.IndexOf("AutoDelayPanel", StringComparison.Ordinal) >= 0) return "自动播放间隔";
            if (path.IndexOf("FontSizePanel", StringComparison.Ordinal) >= 0) return "字号";
            return "";
        }

        /// <summary>
        /// 编号型热点：Object1 / Object2 (1) / Person3 / mobm1 / mobg2 …
        ///
        /// 依据：bundle 清单里这些名字成组出现，且所在根对象名说明了位置
        /// （Botan_CG1_UI / Sister_CG1UI / Sister_CG1_Search / Tabaco_CG_UI /
        ///  SmartPhone_CG_UI / BotanHead_UI / SisterRoom1_UI / MapUI / Circle_UI）。
        /// 画在图上、没有文字，只能按「位置 + 序号」描述 —— 这是诚实的下限，
        /// 不猜剧情语义。
        /// </summary>
        internal static string NumberedHotspotLabel(string name)
        {
            return GameLogic.NumberedHotspotLabel(name);
        }

        /// <summary>从自己往上拼 "A/B/C"（只用于路径判定，最多 depth 层）。</summary>
        private static string PathOfLabel(Transform t, int depth)
        {
            if (t == null) return "";
            var sb = new StringBuilder(64);
            int n = 0;
            for (Transform cur = t; cur != null && n < depth; cur = cur.parent, n++)
            {
                if (sb.Length > 0) sb.Insert(0, '/');
                sb.Insert(0, cur.gameObject.name);
            }
            return sb.ToString();
        }

        private static bool IsAsciiOnly(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c > 127) return false;
            }
            return true;
        }
    }
}
