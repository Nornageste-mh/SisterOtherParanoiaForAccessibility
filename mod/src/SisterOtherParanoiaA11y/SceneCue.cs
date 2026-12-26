using System;
using System.Collections.Generic;
using Naninovel;
using Naninovel.Commands;

namespace SisterOtherParanoiaA11y
{
    /// <summary>
    /// 场景与交互界面提示（L3）：
    ///
    /// 本作大量探索与章节选择通过 @showUI 弹出可交互 uGUI 面板（如蜘蛛网 SpiderUI、
    /// 商店 OP_Store、手机 SmartPhone、人物选择 CircleCG、画面调查 Botan_CG1_UI 等）
    /// 后接 @stop 停住剧情。如果不播报，视障玩家只会听到剧情突然安静，不知道该进导航操作。
    ///
    /// 本模块监听 IScriptPlayer.OnCommandExecutionStart：
    ///   · ShowUI 命中交互界面 → 温和提示「已打开：XX。按 &lt;导航键&gt; 进入导航操作。」（不打断上一句台词）
    ///   · PlayCreditsMovie → 提示「正在播放制作人员名单。」
    /// </summary>
    internal static class SceneCue
    {
        private static IScriptPlayer _player;
        private static bool _attached;

        public static void Attach()
        {
            if (_attached) return;
            try
            {
                _player = Engine.GetService<IScriptPlayer>();
                _player.OnCommandExecutionStart += OnCommandExecutionStart;
                _attached = true;
                Plugin.Log.LogInfo("[SceneCue] 已挂载（交互界面与演出提示）。");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[SceneCue] Attach 失败: " + e);
            }
        }

        public static void Detach()
        {
            if (!_attached) return;
            try { if (_player != null) _player.OnCommandExecutionStart -= OnCommandExecutionStart; } catch { }
            _attached = false;
        }

        internal static string DescribeShowUi(string uiName)
        {
            return GameLogic.DescribeShowUi(uiName);
        }

        internal static string CurrentLocale()
        {
            try
            {
                if (Engine.Initialized)
                {
                    var l10n = Engine.GetService<ILocalizationManager>();
                    if (l10n != null && !string.IsNullOrEmpty(l10n.SelectedLocale))
                        return l10n.SelectedLocale;
                }
            }
            catch { }
            return "zh";
        }

        private static bool AudioDescEnabled()
        {
            return Plugin.CfgAudioDescription == null || Plugin.CfgAudioDescription.Value;
        }

        private static void OnCommandExecutionStart(Command command)
        {
            if (Plugin.CfgSceneCues != null && !Plugin.CfgSceneCues.Value) return;
            try
            {
                string locale = CurrentLocale();
                if (command is PlayCreditsMovie)
                {
                    string ad = AudioDescEnabled() ? GameLogic.DescribeSceneAudio("PlayCreditsMovie", locale) : "";
                    Repeat.Say(ad.Length > 0 ? ad : "正在播放制作人员名单。", false);
                    return;
                }

                var show = command as ShowUI;
                if (show == null || show.UINames == null) return;
                var list = show.UINames.ToReadOnlyList();
                if (list == null || list.Count == 0) return;

                bool nativeFocus = Plugin.CfgNativeFocus == null || Plugin.CfgNativeFocus.Value;
                string navKey = Plugin.CfgNavKey != null ? Plugin.CfgNavKey.Value.Trim() : "";
                bool menuNav = Plugin.CfgMenuNav != null && Plugin.CfgMenuNav.Value;

                for (int i = 0; i < list.Count; i++)
                {
                    string uiName = list[i];
                    string hint = DescribeShowUi(uiName);
                    string ad = AudioDescEnabled() ? GameLogic.DescribeSceneAudio(uiName, locale) : "";
                    if (hint.Length == 0 && ad.Length == 0) continue;

                    string msg = "";
                    if (ad.Length > 0) msg += ad;
                    if (hint.Length > 0)
                    {
                        string lang = GameLogic.NormalizeLocale(locale);
                        if (lang == "ja")
                        {
                            if (nativeFocus) msg += " 方向キーで選択、Enterで決定。";
                        }
                        else if (lang == "en")
                        {
                            if (nativeFocus) msg += " Use arrow keys to navigate and Enter to confirm.";
                        }
                        else
                        {
                            if (ad.Length == 0) msg += "已打开：" + hint + "。";
                            if (nativeFocus) msg += "方向键切换，回车确认。";
                            else if (menuNav && navKey.Length > 0 && !UiNav.Active) msg += "按 " + navKey + " 进入导航操作。";
                        }
                    }
                    if (msg.Length > 0) SpeechQueue.SayLong(msg.Trim(), false);
                    return;
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[SceneCue] OnCommandExecutionStart 异常: " + e.Message);
            }
        }
    }
}
