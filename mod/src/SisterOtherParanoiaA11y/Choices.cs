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
        }

        private static IChoiceHandlerManager _mgr;
        private static bool _attached;
        private static readonly List<Item> _items = new List<Item>();
        private static readonly List<Item> _scratch = new List<Item>();
        private static string _lastAnnounce = "";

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
                        Item it;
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

            if (SameAsCache()) return;
            _items.Clear();
            _items.AddRange(_scratch);
            if (_items.Count == 0) { _lastAnnounce = ""; return; }

            if (Plugin.CfgReadChoices != null && !Plugin.CfgReadChoices.Value) return;
            _lastAnnounce = BuildAnnouncement();
            Speech.Speak(_lastAnnounce, true);
        }

        private static bool SameAsCache()
        {
            if (_items.Count != _scratch.Count) return false;
            for (int i = 0; i < _items.Count; i++)
                if (_items[i].Id != _scratch[i].Id || _items[i].Locked != _scratch[i].Locked)
                    return false;
            return true;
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
                Speech.Speak("没有第 " + n + " 项。", true);
                return;
            }
            Item item = _items[n - 1];
            if (item.Locked)
            {
                Speech.Speak("第 " + n + " 项未解锁。", true);
                return;
            }
            Speech.Speak("已选择：" + item.Text, true);
            try
            {
                item.Actor.HandleChoice(item.Id);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[Choices] HandleChoice 异常: " + e);
            }
            Clear();
        }

        /// <summary>Backspace：重播最近一次选项列表的完整播报。</summary>
        public static void RepeatAnnounce()
        {
            if (string.IsNullOrEmpty(_lastAnnounce))
            {
                Speech.Speak("当前没有选项。", true);
                return;
            }
            Speech.Speak(_lastAnnounce, true);
        }

        public static void Clear()
        {
            _items.Clear();
            _lastAnnounce = "";
        }

        public static void Detach()
        {
            _mgr = null;
            _attached = false;
            Clear();
        }
    }
}
