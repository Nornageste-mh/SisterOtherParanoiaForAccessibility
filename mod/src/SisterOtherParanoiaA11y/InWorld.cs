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
    /// 起因（实机反馈）：剧情里会随剧本动态出现/消失一批可点击的东西，读屏用户
    /// 既听不到它们存在，也没法用键盘点。这些物件**不是 Selectable**，UiNav 扫不到；
    /// 它们也不是 @waitClick 的目标（那是 Hotspots 负责的 ClickAdvanceTarget）。
    ///
    /// 全量枚举依据（反编译 Assembly-CSharp 全文 grep `OnMouseDown` / `OnMouseEnter`，
    /// 只有这 5 处，无遗漏）：
    ///   · WorldScriptTriggerButton.cs:181  OnMouseDown —— 世界物件，点一下播一段剧本
    ///       （public scriptPath / scriptLabel；private clicked / spawnGateOpen /
    ///        dissolveTarget；有 ModalUIBlocked 与变量门禁）
    ///   · nysec.UI\WorldHoverTrigger.cs:27 OnMouseEnter —— 悬停触发器（进门/出门事件）
    ///   · Projects.Background\StarClickHandler.cs:25 OnMouseDown —— 星星点击（只播动画）
    ///   · nysec.UI\ClickAdvanceTarget.cs:95 由 Hotspots 负责，这里**排除**
    ///   · nysec.UI\WorldScriptTriggerButton 同时有 OnMouseEnter（悬停变色，无非必要）
    ///
    /// 键盘通路：反射调用游戏自己的私有 OnMouseDown（= 玩家点它时走的那条路），
    /// **不模拟鼠标、不 SendInput**。调用前先按游戏自己的门禁判断能不能点：
    ///   WorldScriptTriggerButton 一旦 clicked=true 就再也不响应，所以「条件不满足
    ///   就不许点」这条必须在这里挡（否则会把一次性物件白白消耗掉）。
    ///
    /// 铁律：字段名/方法名全部来自反编译实查，不猜。
    /// </summary>
    internal static class InWorld
    {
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
        private static MethodInfo _wstbDown, _starDown, _hoverFire;
        private static FieldInfo _wstbClicked, _wstbGateOpen, _wstbDissolve, _hoverInside, _hoverEntered;

        /// <summary>外部（Plugin.Update）每帧调用一次。</summary>
        public static void Tick()
        {
            if (Plugin.CfgReadInWorld != null && !Plugin.CfgReadInWorld.Value)
            {
                if (_entries.Count > 0) { _entries.Clear(); _announced = ""; }
                return;
            }
            if (UiNav.Active) return;                    // 导航模式下键盘归 UiNav
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + PollSeconds;

            try { Poll(); }
            catch (Exception e) { Plugin.Log.LogWarning("[InWorld] 扫描异常: " + e.Message); }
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
                Speech.Speak("第 " + n + " 项" + (string.IsNullOrEmpty(e.Blocked) ? "现在不能点" : e.Blocked) + "。", true);
                return true;
            }

            bool ok = Activate(e);
            Speech.Speak(ok ? "已点击第 " + n + " 项：" + e.Label + "。"
                            : "第 " + n + " 项没能点下去。", true);
            _entries.Clear();          // 点完立刻失效，等下次轮询重建
            _announced = "";
            _nextPoll = 0f;
            return true;
        }

        public static bool HasEntries { get { return _entries.Count > 0; } }

        // ================= 轮询与播报 =================

        private static void Poll()
        {
            if (!Engine.Initialized) return;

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
            AddStars(found);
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
            if (_entries.Count == 0) return;
            if (Choices.HasChoices) return;    // 选项优先念，别抢

            var sb = new StringBuilder();
            sb.Append("画面上有 ").Append(_entries.Count).Append(" 个可以点击的地方：");
            for (int i = 0; i < _entries.Count; i++)
            {
                if (i > 0) sb.Append('，');
                sb.Append(i + 1).Append(' ').Append(_entries[i].Label);
                if (!_entries[i].Ready) sb.Append(_entries[i].Hover ? "（悬停型）" : "（现在还不能点）");
            }
            sb.Append("。按数字键选择。");
            Speech.Speak(sb.ToString(), true);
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

                    string blocked = "";
                    bool ready = !modal;
                    if (modal) blocked = "界面挡住了";

                    // 游戏自己的门禁（WorldScriptTriggerButton.cs:181-195）
                    bool clicked = ReadBool(c, _wstbClicked, false);
                    bool gateOpen = ReadBool(c, _wstbGateOpen, true);
                    if (clicked) { ready = false; blocked = "已经点过了"; }          // 一次性物件
                    else if (!gateOpen) { ready = false; blocked = "还在播出现动画"; }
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

        private static void AddStars(List<Entry> found)
        {
            try
            {
                var all = UnityEngine.Object.FindObjectsByType(typeof(Projects.Background.StarClickHandler), UnityEngine.FindObjectsSortMode.None);
                for (int i = 0; i < all.Length; i++)
                {
                    var c = all[i] as Projects.Background.StarClickHandler;
                    if (!Usable(c)) continue;
                    found.Add(new Entry { Comp = c, Label = LabelOf(c), Ready = true });
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[InWorld] StarClickHandler 扫描异常: " + e.Message); }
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
                    Probe();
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
                    // 悬停型的实质是「指针进来」：指针位置我们给不了，直接把状态置成
                    // 指针已在内部，再调它自己的 TryFireEnter（OnMouseEnter 走的就是这条）。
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
                if (e.Comp is Projects.Background.StarClickHandler)
                {
                    if (_starDown == null) return false;
                    _starDown.Invoke(e.Comp, null);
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

        /// <summary>激活中 + 有启用的 Collider2D + 落在屏幕内。</summary>
        private static bool Usable(Component c)
        {
            try
            {
                if (c == null || !c.gameObject.activeInHierarchy) return false;

                var col = c.GetComponent<Collider2D>();
                if (col == null || !col.enabled) return false;

                Camera cam = Camera.main;
                if (cam == null) return true;       // 拿不到相机就别因此漏掉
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
                var cam = Camera.main;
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
                var cam = Camera.main;
                if (col == null || cam == null) return 0f;
                return cam.WorldToScreenPoint(col.bounds.center).x;
            }
            catch { return 0f; }
        }

        /// <summary>
        /// 标签来源（按可靠度）：自身/子树里第一段非空 TMP 文字 → 名字本来就是
        /// 日文/中文时用名字 → 否则「可点击的地方」。绝不念英文标识符（v0.1.0.1 的教训）。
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
            }
            catch { }
            return "可点击的地方";
        }

        private static bool IsAsciiOnly(string s)
        {
            for (int i = 0; i < s.Length; i++) if (s[i] > 127) return false;
            return s.Length > 0;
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

            Type st = typeof(Projects.Background.StarClickHandler);
            _starDown = st.GetMethod("OnMouseDown", RI);

            Type ht = typeof(nysec.UI.WorldHoverTrigger);
            _hoverFire = ht.GetMethod("TryFireEnter", RI);
            _hoverInside = ht.GetField("pointerInside", RI);
            _hoverEntered = ht.GetField("entered", RI);
        }
    }
}
