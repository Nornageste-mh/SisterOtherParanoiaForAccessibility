using System;
using System.Reflection;
using Naninovel;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;

namespace SisterOtherParanoiaA11y
{
    /// <summary>
    /// 选择 / 调查场景的悬停文本直读器（L3，绝不模拟鼠标悬停）。
    ///
    /// 实查依据（Addressables bundle 全量扫描）：
    ///   本作几乎所有调查/人物选择界面（OP_Store_UI、SmartPhone_CG_UI、Circle_UI、
    ///   Botan_CG1_UI、BotanHead_UI、Tabaco_CG_UI、Sister_CG1_Search、Sister_CG1_SearchBad、
    ///   Sister_CG1UI、MapUI、CG1）的按钮都通过 EventTrigger(PointerEnter) → PlayScript
    ///   执行 `@print {T_...} if:{arg}`；10 处 @waitClick 场景热点也通过
    ///   WorldHoverTrigger.onPointerEnter → PlayScript 执行同样语句。
    ///
    /// 本模块只做只读反射提取 PlayScript.scriptText 里的 `{T_...}` 键，并直接从 Naninovel 的
    /// ITextManager("Script") 解析当前语言下的本地化文本：
    ///   · 零鼠标悬停模拟、零 PointerEnter 伪造、零副作用；
    ///   · 天然跟随游戏当前语言（ja / en / zh）。
    /// </summary>
    internal static class HoverText
    {
        private static readonly object LoadHolder = new object();
        private static bool _attached;
        private static bool _probed;
        private static FieldInfo _playScriptText;
        private static FieldInfo _worldHoverEnter;
        private static ITextManager _textMgr;
        private static ILocalizationManager _l10n;

        public static void Attach()
        {
            if (_attached) return;
            try
            {
                _textMgr = Engine.GetService<ITextManager>();
                _l10n = Engine.GetService<ILocalizationManager>();
                if (_l10n != null) _l10n.OnLocaleChanged += OnLocaleChanged;
                EnsureScriptDocumentLoaded();
                _attached = true;
                Plugin.Log.LogInfo("[HoverText] 已挂载（无鼠标悬停直读 ITextManager 本地化描述）。");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[HoverText] Attach 异常: " + e.Message);
            }
        }

        public static void Detach()
        {
            if (!_attached) return;
            _attached = false;
            try { if (_l10n != null) _l10n.OnLocaleChanged -= OnLocaleChanged; } catch { }
            try { _textMgr?.DocumentLoader?.ReleaseAll(LoadHolder); } catch { }
            _textMgr = null;
            _l10n = null;
        }

        private static void OnLocaleChanged(LocaleChangedArgs _)
        {
            EnsureScriptDocumentLoaded();
        }

        private static void EnsureScriptDocumentLoaded()
        {
            try
            {
                if (_textMgr == null) _textMgr = Engine.GetService<ITextManager>();
                if (_textMgr == null) return;
                if (_textMgr.GetDocument("Script") != null) return;
                _textMgr.DocumentLoader?.Load("Script", LoadHolder).Forget();
            }
            catch { }
        }

        /// <summary>
        /// 只读提取挂载在 go 上的悬停描述文本（经本地化与清洗）。无则返回空串。
        /// </summary>
        public static string ReadFor(GameObject go)
        {
            if (go == null || !Engine.Initialized) return "";
            try
            {
                string key = FindKeyOnObject(go);
                if (string.IsNullOrEmpty(key)) return "";
                return ResolveKey(key);
            }
            catch { return ""; }
        }

        private static string FindKeyOnObject(GameObject go)
        {
            Probe();

            // 1) uGUI EventTrigger (PointerEnter)
            var et = go.GetComponent<EventTrigger>();
            if (et != null && et.triggers != null)
            {
                for (int i = 0; i < et.triggers.Count; i++)
                {
                    var entry = et.triggers[i];
                    if (entry == null || entry.eventID != EventTriggerType.PointerEnter || entry.callback == null)
                        continue;
                    string key = ExtractKeyFromEvent(entry.callback);
                    if (!string.IsNullOrEmpty(key)) return key;
                }
            }

            // 2) 2D 碰撞体 WorldHoverTrigger (onPointerEnter)
            var wht = go.GetComponent<nysec.UI.WorldHoverTrigger>();
            if (wht != null && _worldHoverEnter != null)
            {
                var ev = _worldHoverEnter.GetValue(wht) as UnityEventBase;
                if (ev != null)
                {
                    string key = ExtractKeyFromEvent(ev);
                    if (!string.IsNullOrEmpty(key)) return key;
                }
            }

            // 3) 兜底：同对象上直接挂载的 PlayScript
            var scripts = go.GetComponents<Naninovel.PlayScript>();
            if (scripts != null)
            {
                for (int i = 0; i < scripts.Length; i++)
                {
                    string key = ExtractKeyFromPlayScript(scripts[i]);
                    if (!string.IsNullOrEmpty(key)) return key;
                }
            }

            return "";
        }

        private static string ExtractKeyFromEvent(UnityEventBase ev)
        {
            if (ev == null) return "";
            int count = ev.GetPersistentEventCount();
            for (int i = 0; i < count; i++)
            {
                var ps = ev.GetPersistentTarget(i) as Naninovel.PlayScript;
                if (ps == null) continue;
                string key = ExtractKeyFromPlayScript(ps);
                if (!string.IsNullOrEmpty(key)) return key;
            }
            return "";
        }

        private static string ExtractKeyFromPlayScript(Naninovel.PlayScript ps)
        {
            if (ps == null || _playScriptText == null) return "";
            string st = _playScriptText.GetValue(ps) as string;
            return GameLogic.ExtractPrintTextKey(st);
        }

        private static string ResolveKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            if (_textMgr == null) _textMgr = Engine.GetService<ITextManager>();
            if (_textMgr == null) return "";

            string raw = _textMgr.GetRecordValue(key, "Script");
            if (string.IsNullOrEmpty(raw))
            {
                EnsureScriptDocumentLoaded();
                raw = _textMgr.GetRecordValue(key, "Script");
            }
            if (string.IsNullOrEmpty(raw)) return "";
            return TextProc.Clean(raw);
        }

        private static void Probe()
        {
            if (_probed) return;
            _probed = true;
            const BindingFlags RI = BindingFlags.NonPublic | BindingFlags.Instance;
            _playScriptText = typeof(Naninovel.PlayScript).GetField("scriptText", RI);
            _worldHoverEnter = typeof(nysec.UI.WorldHoverTrigger).GetField("onPointerEnter", RI);
        }
    }
}
