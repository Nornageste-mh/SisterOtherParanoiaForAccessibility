using System;
using System.Collections.Generic;
using System.Text;
using Naninovel;

namespace SisterOtherParanoiaA11y
{
    /// <summary>
    /// 选项朗读 + 数字键选择（L3）—— Naninovel 公开事件 + 轮询版。
    ///
    /// 本作选项是 Naninovel 标准选项（P0 实查：全库 4 处 AddChoice 命令；
    /// 没有 ChoiceCommand、没有 MindReadingSideUI——旧模组代码是给早期版本写的）。
    ///
    /// 数据通路（ilspycmd 反编译 Elringus.Naninovel.Runtime.dll 实查）：
    ///   IChoiceHandlerManager.Actors → IChoiceHandlerActor.Choices : IReadOnlyList&lt;ChoiceState&gt;
    ///     · ChoiceState.Id (string)、.Summary (LocalizableText，隐式转 string)、
    ///       .Locked (bool，未解锁分支)
    ///   程序化选中：IChoiceHandlerActor.HandleChoice(string id) —— 面板按钮点击
    ///   最终也是走到这条（ChoiceHandlerPanel.OnChoice → actor）。
    ///   **没有 SendChoice**（本作运行时确认不存在该方法，不猜）。
    ///
    /// 轮询（而不是事件）：Naninovel 没有「选项列表变化」的公开事件；
    /// 旧模组 1.2.0 已用同样的 Actors 轮询在实机跑通（GameHooks.PollChoices）。
    /// 轮询在 Update 里做，选项列表与上次逐项比较、变化才播报（去重）。
    /// </summary>
    internal static class Choices
    {
        private struct Item
        {
            public string Id;
            public string Text;
            public bool Locked;
            public IChoiceHandlerActor Actor;
            public UnityEngine.UI.Button Button;   // 面板兜底路径用（Actor 为空时）
        }

        // 选项在重读缓冲区里的临时优先项标签：Push / Drop 必须成对，
        // 选项消失后重读要退回台词（Repeat 的三条规则之二）。
        private const string ChoicesTag = "choices";

        private static IChoiceHandlerManager _mgr;
        private static bool _attached;
        private static readonly List<Item> _items = new List<Item>();
        private static readonly List<Item> _scratch = new List<Item>();

        public static bool HasChoices { get { return _items.Count > 0; } }

        public static void Attach()
        {
            if (_attached) return;
            try
            {
                _mgr = Engine.GetService<IChoiceHandlerManager>();
                _attached = true;
                Plugin.Log.LogInfo("[Choices] 已挂载（轮询 IChoiceHandlerManager.Actors）。");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[Choices] Attach 失败: " + e);
            }
        }

        public static void Update()
        {
            if (!_attached) return;
            _scratch.Clear();
            try
            {
                foreach (var actor in _mgr.Actors)
                {
                    var cha = actor as IChoiceHandlerActor;
                    if (cha == null) continue;
                    foreach (var c in cha.Choices)
                    {
                        string s = TextProc.Clean(c.Summary);  // LocalizableText → string
                        if (string.IsNullOrWhiteSpace(s)) continue;
                        Item it = default(Item);
                        it.Id = c.Id;
                        it.Text = s;
                        it.Locked = c.Locked;
                        it.Actor = cha;
                        _scratch.Add(it);
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Choices] 轮询异常: " + e.Message);
                return;
            }

            // 兜底：Actors 轮询拿不到，但画面上确实弹出了选项面板时，
            // 直接从面板的选项按钮里读（v0.1.0.2 加入）。依据：
            //   ChoiceHandlerPanel.ChoiceButtons (protected List<ChoiceHandlerButton>)
            //   ChoiceHandlerButton.ChoiceState (public ChoiceState)
            //   ScriptableButton.UIComponent.onClick.Invoke() → OnButtonClick → 面板 → actor
            if (_scratch.Count == 0) FillFromPanel();

            if (SameAsCache()) return;
            _items.Clear();
            _items.AddRange(_scratch);
            if (_items.Count == 0)
            {
                // 选项消失：撤掉临时优先项，重读退回最近一条台词（不能念已经不存在的选项）
                Repeat.Drop(ChoicesTag);
                return;
            }

            string announcement = BuildAnnouncement();
            if (Plugin.CfgReadChoices == null || Plugin.CfgReadChoices.Value)
            {
                // 进缓冲区 + 播报，并在重读时优先于台词
                Repeat.Push(announcement, ChoicesTag, true);
            }
            else
            {
                // 关掉「朗读选项」时不自动念，但仍进缓冲区 —— 玩家按重读键必须还能听到
                Repeat.Note(announcement);
            }
        }

        private static bool SameAsCache()
        {
            if (_items.Count != _scratch.Count) return false;
            for (int i = 0; i < _items.Count; i++)
            {
                // 文本也要比：同一批 Id 换了文案（本地化切换 / 动态 Summary）时必须重播
                if (_items[i].Id != _scratch[i].Id
                    || _items[i].Locked != _scratch[i].Locked
                    || _items[i].Text != _scratch[i].Text)
                    return false;
            }
            return true;
        }

        // ================= 面板兜底（v0.1.0.2） =================

        private static Naninovel.UI.ChoiceHandlerPanel _panel;
        private static System.Reflection.PropertyInfo _procButtons;
        private static bool _panelProbed;

        private static void FillFromPanel()
        {
            try
            {
                if (!_panelProbed)
                {
                    _panelProbed = true;
                    // ChoiceHandlerPanel.ChoiceButtons 是 protected 属性，反射取只读副本
                    for (var t = typeof(Naninovel.UI.ChoiceHandlerPanel); t != null; t = t.BaseType)
                    {
                        var p = t.GetProperty("ChoiceButtons",
                            System.Reflection.BindingFlags.Instance |
                            System.Reflection.BindingFlags.NonPublic |
                            System.Reflection.BindingFlags.Public);
                        if (p != null) { _procButtons = p; break; }
                    }
                }
                if (_procButtons == null) return;

                if (_panel == null) _panel = Engine.GetService<IUIManager>().GetUI<Naninovel.UI.ChoiceHandlerPanel>();
                if (_panel == null || !_panel.Visible) return;

                var list = _procButtons.GetValue(_panel) as System.Collections.IEnumerable;
                if (list == null) return;

                foreach (var o in list)
                {
                    var btn = o as Naninovel.UI.ChoiceHandlerButton;
                    if (btn == null) continue;
                    var st = btn.ChoiceState;
                    string s = TextProc.Clean(st.Summary);
                    if (string.IsNullOrWhiteSpace(s)) continue;
                    Item it = default(Item);
                    it.Id = st.Id;
                    it.Text = s;
                    it.Locked = st.Locked;
                    it.Actor = null;
                    it.Button = btn.GetComponent<UnityEngine.UI.Button>();
                    _scratch.Add(it);
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Choices] 面板兜底异常: " + e.Message);
            }
        }

        private static string BuildAnnouncement()
        {
            var sb = new StringBuilder();
            sb.Append("出现 ").Append(_items.Count).Append(" 个选项。");
            for (int i = 0; i < _items.Count; i++)
            {
                sb.Append("第 ").Append(i + 1).Append(" 项：").Append(_items[i].Text);
                if (_items[i].Locked) sb.Append("（未解锁）");
                sb.Append("。");
            }
            bool hotkeys = Plugin.CfgChoiceHotkeys == null || Plugin.CfgChoiceHotkeys.Value;
            if (hotkeys) sb.Append("按数字键选择。");
            return sb.ToString();
        }

        /// <summary>数字键 1-9 选中对应选项（Plugin 在无选项时转给 Hotspots）。</summary>
        public static void HandleDigit(int n)
        {
            if (!_attached || _items.Count == 0) return;
            if (Plugin.CfgChoiceHotkeys != null && !Plugin.CfgChoiceHotkeys.Value) return;
            if (n < 1 || n > 9 || n > _items.Count)
            {
                Repeat.Say("没有第 " + n + " 项。", true);
                return;
            }
            Item item = _items[n - 1];
            if (item.Locked)
            {
                Repeat.Say("第 " + n + " 项未解锁。", true);
                return;
            }
            Repeat.Say("已选择：" + item.Text, true);
            try
            {
                if (item.Actor != null) item.Actor.HandleChoice(item.Id);
                else if (item.Button != null) item.Button.onClick.Invoke();
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[Choices] HandleChoice 异常: " + e);
            }
            Clear();
        }

        // 重读统一走 L1 的 Repeat.Again()：选项挂在缓冲区优先项上时自然先念选项，
        // 选项消失（Drop）后自动退回台词。逐作层不再自己保存「上次播报」。

        /// <summary>
        /// 清空当前选项列表并撤掉重读优先项。
        /// 选中之后调用：先播「已选择」，再撤优先项 —— 重读会退回刚播的那句「已选择」。
        /// </summary>
        public static void Clear()
        {
            _items.Clear();
            Repeat.Drop(ChoicesTag);
        }

        public static void Detach()
        {
            _mgr = null;
            _attached = false;
            Clear();
        }
    }
}
