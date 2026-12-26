using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Naninovel;
using TMPro;
using UnityEngine;

namespace SisterOtherParanoiaA11y
{
    /// <summary>
    /// 本作特有形态②：剧情画面里的「世界里」可点击物件（不是 uGUI 控件）。
    ///
    /// 全量枚举依据（反编译 Assembly-CSharp 全文 grep OnMouseDown / OnMouseEnter）：
    ///   · WorldScriptTriggerButton —— 世界物件，点一下播一段剧本
    ///   · nysec.UI.WorldHoverTrigger —— 悬停触发器（若与 ClickAdvanceTarget 同对象则让给 Hotspots）
    ///   · Projects.Background.StarClickHandler —— 星星点击
    ///   · nysec.UI.ClickAdvanceTarget —— 由 Hotspots 负责，这里排除
    ///
    /// 键盘通路：反射调用游戏自己的私有 OnMouseDown / TryFireEnter，不模拟鼠标、不 SendInput。
    /// </summary>
    internal static class InWorld
    {
        private const string InWorldTag = "inworld";

        private sealed class Entry
        {
            public Component Comp;
            public string Label;
            public bool Hover;      // true = WorldHoverTrigger（悬停型）
            public bool Ready;      // 游戏自己的门禁是否允许触发
            public string Blocked;  // Ready=false 时的人话原因
        }

        private const float PollSeconds = 0.6f;

        private static readonly List<Entry> _entries = new List<Entry>();
        private static float _nextPoll;
        private static string _announced = "";

        // ---- 反射缓存（只查一次；null 表示查过没有） ----
        private static bool _probed;
        private static MethodInfo _wstbDown, _hoverFire, _hoverReqOk;
        private static FieldInfo _wstbClicked, _wstbGateOpen, _wstbDissolve, _wstbSfxOnly, _wstbSetVar, _wstbReqVars, _hoverInside, _hoverEntered;
        private static FieldInfo _playScriptText;

        /// <summary>外部（Plugin.Update）每帧调用一次。</summary>
        public static void Tick()
        {
            if (Plugin.CfgReadInWorld != null && !Plugin.CfgReadInWorld.Value)
            {
                ClearEntries();
                return;
            }
            if (UiNav.Active) return;                    // 导航模式下键盘归 UiNav
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + PollSeconds;

            try { Poll(); }
            catch (Exception e) { Plugin.Log.LogWarning("[InWorld] 扫描异常: " + e.Message); }
        }

        private static void ClearEntries()
        {
            if (_entries.Count > 0 || _announced.Length > 0)
            {
                _entries.Clear();
                _announced = "";
                Repeat.Drop(InWorldTag);
            }
        }

        /// <summary>数字键 1-9 → 触发对应物件。返回 true 表示已消化这次按键。</summary>
        public static bool HandleDigit(int n)
        {
            if (n < 1 || _entries.Count == 0) return false;
            int idx = n - 1;
            if (idx >= _entries.Count || idx > 8) return false;

            Entry e = _entries[idx];
            if (e == null || e.Comp == null) return false;

            if (!e.Ready)
            {
                Repeat.Say("第 " + n + " 项" + (string.IsNullOrEmpty(e.Blocked) ? "现在不能点" : e.Blocked) + "。", true);
                return true;
            }

            bool ok = Activate(e);
            Repeat.Drop(InWorldTag);
            Repeat.Say(ok ? "已点击第 " + n + " 项：" + e.Label + "。"
                          : "第 " + n + " 项没能点下去。", true);
            _entries.Clear();          // 点完立刻失效，等下次轮询重建
            _announced = "";
            // 若点中的是无门禁的直接转场窗口（如 Igusa_End），点击后游戏要播 5-7 秒消散动画再切剧本；
            // 此时延迟 8 秒再重扫，避免动画播完前把正在消失的其它陷阱窗口再报一遍误导玩家继续按。
            // 多窗口收集谜题（requiredVariablesForScript 非空）则立即重扫以便连续点击下一个。
            _nextPoll = (ok && IsDirectTransitionTrigger(e.Comp))
                ? (Time.unscaledTime + 8.0f)
                : 0f;
            return true;
        }

        public static bool HasEntries { get { return _entries.Count > 0; } }

        // ================= 轮询与播报 =================

        private static void Poll()
        {
            if (!Engine.Initialized) return;

            // @waitClick 正在等待场景热点时，数字键归 Hotspots，不在上面叠播世界物件
            // （Ending / Grand 场景背景同时挂了 16-17 个装饰性 Window）。
            if (Hotspots.IsWaiting)
            {
                ClearEntries();
                return;
            }

            var found = new List<Entry>();

            // 模态 UI 打开时游戏自己也拒绝点击（WorldScriptTriggerButton.ModalUIBlocked）
            bool modal = false;
            try
            {
                var ui = Engine.GetService<IUIManager>();
                modal = ui != null && ui.AnyModal;
            }
            catch { }

            AddWorldScriptTriggers(found, modal);
            // 注意：StarClickHandler 只是背景装饰星星（点击只播摇晃动画、不推进剧情也不消失），
            // 全程 7 颗同时存在会反复刷屏并劫持退格重读，故不纳入自动播报。
            AddHoverTriggers(found);

            // 按屏幕位置排序（上到下、左到右），编号才稳定、可预测
            try
            {
                found.Sort((a, b) =>
                {
                    float ay = ScreenY(a.Comp), by = ScreenY(b.Comp);
                    if (Math.Abs(ay - by) > 1f) return by.CompareTo(ay);   // 屏幕 y 向下增大
                    return ScreenX(a.Comp).CompareTo(ScreenX(b.Comp));
                });
            }
            catch { }

            _entries.Clear();
            for (int i = 0; i < found.Count && i < 9; i++) _entries.Add(found[i]);

            string fp = Fingerprint();
            if (fp == _announced) return;
            _announced = fp;
            if (_entries.Count == 0)
            {
                Repeat.Drop(InWorldTag);
                return;
            }
            if (Choices.HasChoices) return;    // 选项优先念，别抢

            var sb = new StringBuilder();
            if (Plugin.CfgAudioDescription == null || Plugin.CfgAudioDescription.Value)
            {
                bool hasEye = false;
                for (int i = 0; i < _entries.Count; i++)
                    if (_entries[i].Comp is WorldScriptTriggerButton) { hasEye = true; break; }
                if (hasEye)
                {
                    string ad = GameLogic.DescribeSceneAudio("EyeWindows", SceneCue.CurrentLocale());
                    if (ad.Length > 0) sb.Append(ad);
                }
            }
            sb.Append("画面上有 ").Append(_entries.Count).Append(" 个可以点击的地方：");
            for (int i = 0; i < _entries.Count; i++)
            {
                if (i > 0) sb.Append('，');
                sb.Append(i + 1).Append(' ').Append(_entries[i].Label);
                if (!_entries[i].Ready) sb.Append(_entries[i].Hover ? "（悬停型）" : "（还在出现中）");
            }
            sb.Append("。按数字键选择。");
            // 不打断正在念的台词，同时推入重读优先项以便按退格重听
            Repeat.Push(sb.ToString(), InWorldTag, false);
        }

        private static string Fingerprint()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < _entries.Count; i++)
            {
                sb.Append(_entries[i].Comp != null ? _entries[i].Comp.GetInstanceID() : 0)
                  .Append(':').Append(_entries[i].Label).Append(':').Append(_entries[i].Ready ? 1 : 0).Append(';');
            }
            return sb.ToString();
        }

        private static void AddWorldScriptTriggers(List<Entry> found, bool modal)
        {
            try
            {
                var all = UnityEngine.Object.FindObjectsByType(typeof(WorldScriptTriggerButton), UnityEngine.FindObjectsSortMode.None);
                for (int i = 0; i < all.Length; i++)
                {
                    var c = all[i] as WorldScriptTriggerButton;
                    if (!Usable(c)) continue;

                    Probe();

                    // 已点过的一次性物件（clicked == true）不再占编号，避免多窗口谜题里重复占坑
                    bool clicked = ReadBool(c, _wstbClicked, false);
                    if (clicked) continue;

                    // 纯音效装饰窗口（sfxOnlyOnClick 或无剧本且无变量）不推进剧情、不会消失，
                    // 避免在 Ending / Grand 等场景里刷屏干扰主线操作。
                    if (ReadBool(c, _wstbSfxOnly, false)) continue;
                    string setVar = _wstbSetVar != null ? (_wstbSetVar.GetValue(c) as string) : null;
                    if (string.IsNullOrEmpty(c.scriptPath) && string.IsNullOrEmpty(setVar)) continue;

                    string blocked = "";
                    bool ready = !modal;
                    if (modal) blocked = "界面挡住了";

                    bool gateOpen = ReadBool(c, _wstbGateOpen, true);
                    if (!gateOpen) { ready = false; blocked = "还在播出现动画"; }
                    else if (_wstbDissolve != null)
                    {
                        var dissolve = _wstbDissolve.GetValue(c) as nysec.Effects.EyeRevealEffect;
                        if (dissolve != null && !dissolve.CanStartDissolve)
                        {
                            ready = false;
                            blocked = "还在播出现动画";
                        }
                    }

                    found.Add(new Entry { Comp = c, Label = LabelOf(c), Ready = ready, Blocked = blocked });
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[InWorld] WorldScriptTriggerButton 扫描异常: " + e.Message); }
        }

        private static void AddHoverTriggers(List<Entry> found)
        {
            try
            {
                var all = UnityEngine.Object.FindObjectsByType(typeof(nysec.UI.WorldHoverTrigger), UnityEngine.FindObjectsSortMode.None);
                for (int i = 0; i < all.Length; i++)
                {
                    var c = all[i] as nysec.UI.WorldHoverTrigger;
                    if (!Usable(c)) continue;
                    // 同对象上已有 ClickAdvanceTarget 时归 Hotspots 管，不重复播报
                    if (c.GetComponent<nysec.UI.ClickAdvanceTarget>() != null) continue;
                    Probe();
                    if (ReadBool(c, _hoverEntered, false)) continue;
                    if (_hoverReqOk != null)
                    {
                        object ok = _hoverReqOk.Invoke(c, null);
                        if (ok is bool b && !b) continue;
                    }
                    found.Add(new Entry { Comp = c, Label = LabelOf(c), Ready = true, Hover = true });
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[InWorld] WorldHoverTrigger 扫描异常: " + e.Message); }
        }

        /// <summary>激活：走游戏自己的入口，不模拟鼠标。</summary>
        private static bool Activate(Entry e)
        {
            try
            {
                Probe();
                if (e.Hover)
                {
                    if (_hoverInside == null || _hoverFire == null || _hoverEntered == null) return false;
                    _hoverInside.SetValue(e.Comp, true);
                    _hoverEntered.SetValue(e.Comp, false);
                    _hoverFire.Invoke(e.Comp, null);
                    return true;
                }

                if (e.Comp is WorldScriptTriggerButton)
                {
                    if (_wstbDown == null) return false;
                    _wstbDown.Invoke(e.Comp, null);
                    return true;
                }
                return false;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("[InWorld] Activate 异常: " + ex.Message);
                return false;
            }
        }

        // ================= 可见性 / 标签 =================

        private static Camera ActiveCamera()
        {
            try
            {
                if (Engine.Initialized)
                {
                    var cm = Engine.GetService<ICameraManager>();
                    if (cm != null && cm.Camera != null) return cm.Camera;
                }
            }
            catch { }
            return Camera.main;
        }

        /// <summary>激活中 + 有启用的 Collider2D + 落在屏幕内。</summary>
        private static bool Usable(Component c)
        {
            try
            {
                if (c == null || !c.gameObject.activeInHierarchy) return false;

                var col = c.GetComponent<Collider2D>();
                if (col == null || !col.enabled) return false;

                Camera cam = ActiveCamera();
                if (cam == null) return true;
                Vector2 p = col.bounds.center;
                Vector3 sp = cam.WorldToScreenPoint(p);
                if (sp.z <= 0f) return false;
                if (sp.x < 0f || sp.x > Screen.width || sp.y < 0f || sp.y > Screen.height) return false;
                return true;
            }
            catch { return false; }
        }

        private static float ScreenY(Component c)
        {
            try
            {
                var col = c != null ? c.GetComponent<Collider2D>() : null;
                var cam = ActiveCamera();
                if (col == null || cam == null) return 0f;
                return cam.WorldToScreenPoint(col.bounds.center).y;
            }
            catch { return 0f; }
        }

        private static float ScreenX(Component c)
        {
            try
            {
                var col = c != null ? c.GetComponent<Collider2D>() : null;
                var cam = ActiveCamera();
                if (col == null || cam == null) return 0f;
                return cam.WorldToScreenPoint(col.bounds.center).x;
            }
            catch { return 0f; }
        }

        /// <summary>按屏幕九宫格位置给出方向描述（左上方 / 中央 / 右下方等），不涉及剧透。</summary>
        internal static string PositionHint(float nx, float ny)
        {
            return GameLogic.PositionHint(nx, ny);
        }

        /// <summary>
        /// 标签来源（按可靠度）：自身/子树里第一段非空 TMP 文字 → 名字本来就是
        /// 日文/中文时用名字 → 否则按屏幕位置 + 类型描述（如「左上方窗口」「中央星星」）。
        /// 绝不念英文标识符。
        /// </summary>
        private static string LabelOf(Component c)
        {
            try
            {
                var texts = c.GetComponentsInChildren<TMP_Text>(true);
                for (int i = 0; i < texts.Length; i++)
                {
                    var t = texts[i];
                    if (t == null || string.IsNullOrWhiteSpace(t.text)) continue;
                    string s = TextProc.Clean(t.text);
                    if (string.IsNullOrWhiteSpace(s)) continue;
                    return s;
                }

                string n = c.gameObject.name;
                if (!string.IsNullOrEmpty(n) && !IsAsciiOnly(n)) return n;

                string pos = "";
                if (Screen.width > 0 && Screen.height > 0)
                {
                    float nx = ScreenX(c) / Screen.width;
                    float ny = ScreenY(c) / Screen.height;
                    pos = PositionHint(nx, ny);
                }

                if (c is Projects.Background.StarClickHandler) return pos + "星星";
                if (c is WorldScriptTriggerButton)
                {
                    string eyeMsg = ReadSiblingPrinterText(c);
                    if (!string.IsNullOrEmpty(eyeMsg))
                        return pos + "窗口「" + eyeMsg + "」";
                    return pos + "窗口";
                }
                return pos.Length > 0 ? pos + "可点击的地方" : "可点击的地方";
            }
            catch { }
            return "可点击的地方";
        }

        /// <summary>
        /// 本作 EyeReveal 窗口预制体（如 Igusa4 的 5 扇眼窗）会在父节点下挂一个同级
        /// TextPrinter（Naninovel.PlayScript），用 `@printer EyeMessageN` 把该窗口对应的
        /// 线索文字印在窗口上。这里按同名 printerId 从 ITextPrinterManager 读出当前可见的
        /// 本地化文字，让视障玩家与明眼玩家获得完全同等的窗口线索（不涉及剧透）。
        /// </summary>
        private static string ReadSiblingPrinterText(Component c)
        {
            try
            {
                if (c == null || c.transform.parent == null || !Engine.Initialized) return "";
                Probe();
                var scripts = c.transform.parent.GetComponentsInChildren<Naninovel.PlayScript>(true);
                if (scripts == null || scripts.Length == 0) return "";

                var mgr = Engine.GetService<ITextPrinterManager>();
                if (mgr == null) return "";

                for (int i = 0; i < scripts.Length; i++)
                {
                    var ps = scripts[i];
                    if (ps == null) continue;
                    string st = _playScriptText != null ? (_playScriptText.GetValue(ps) as string) : null;
                    string pid = ExtractPrinterId(st);
                    if (string.IsNullOrEmpty(pid)) continue;

                    var actor = mgr.GetActor(pid);
                    if (actor == null || actor.Messages == null || actor.Messages.Count == 0) continue;
                    for (int m = actor.Messages.Count - 1; m >= 0; m--)
                    {
                        string cleaned = TextProc.Clean(actor.Messages[m].Text);
                        if (!string.IsNullOrWhiteSpace(cleaned))
                        {
                            return cleaned;
                        }
                    }
                }
            }
            catch { }
            return "";
        }

        internal static string ExtractPrinterId(string scriptText)
        {
            return GameLogic.ExtractPrinterId(scriptText);
        }

        private static bool IsAsciiOnly(string s)
        {
            for (int i = 0; i < s.Length; i++) if (s[i] > 127) return false;
            return s.Length > 0;
        }

        private static bool IsDirectTransitionTrigger(Component c)
        {
            var w = c as WorldScriptTriggerButton;
            if (w == null || string.IsNullOrEmpty(w.scriptPath)) return false;
            try
            {
                Probe();
                var req = _wstbReqVars != null ? (_wstbReqVars.GetValue(w) as string[]) : null;
                return req == null || req.Length == 0;
            }
            catch { return false; }
        }

        private static bool ReadBool(object target, FieldInfo f, bool fallback)
        {
            try
            {
                if (f == null || target == null) return fallback;
                object v = f.GetValue(target);
                return v is bool ? (bool)v : fallback;
            }
            catch { return fallback; }
        }

        private static void Probe()
        {
            if (_probed) return;
            _probed = true;
            const BindingFlags RI = BindingFlags.NonPublic | BindingFlags.Instance;

            Type t = typeof(WorldScriptTriggerButton);
            _wstbDown = t.GetMethod("OnMouseDown", RI);
            _wstbClicked = t.GetField("clicked", RI);
            _wstbGateOpen = t.GetField("spawnGateOpen", RI);
            _wstbDissolve = t.GetField("dissolveTarget", RI);
            _wstbSfxOnly = t.GetField("sfxOnlyOnClick", RI);
            _wstbSetVar = t.GetField("setVariableOnClick", RI);
            _wstbReqVars = t.GetField("requiredVariablesForScript", RI);

            Type ht = typeof(nysec.UI.WorldHoverTrigger);
            _hoverFire = ht.GetMethod("TryFireEnter", RI);
            _hoverInside = ht.GetField("pointerInside", RI);
            _hoverEntered = ht.GetField("entered", RI);
            _hoverReqOk = ht.GetMethod("AreRequiredVariablesSatisfied", RI);

            _playScriptText = typeof(Naninovel.PlayScript).GetField("scriptText", RI);
        }
    }
}
