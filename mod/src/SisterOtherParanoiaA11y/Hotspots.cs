using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Naninovel;

namespace SisterOtherParanoiaA11y
{
    /// <summary>
    /// 本作特有形态①：场景热点点击（@waitClick 命令）。
    ///
    /// WaitClick（CustomCommands\WaitClick.cs 反编译实查，[CommandAlias("waitClick")]）：
    ///   · Execute 里 Engine.GetService&lt;IInputManager&gt;().ProcessInput = false
    ///     （禁用 Naninovel 自己的输入，finally 恢复）
    ///   · once:true 时跳过 CustomVariable "Clicked_"+id == true 的目标；若全部已点过，
    ///     WaitClick 会立即返回不等待。
    ///   · 每帧 UniTask.Yield 循环，等 ClickAdvanceTarget.ConsumeAnyClick(id)（任意
    ///     目标被点）或鼠标按下命中 AnyContainsScreenPoint
    ///   · 命中后把点击到的 id 写进 ResultVariable；once 时写 "Clicked_"+id=true
    ///
    /// 键盘通路（本作实查 nysec.UI\ClickAdvanceTarget.cs）：
    ///   · private static Dictionary&lt;string, List&lt;ClickAdvanceTarget&gt;&gt; registry —— id → 目标
    ///   · private bool clickedThisFrame —— OnMouseDown 置位，ConsumeClick 消费
    ///   · 因此数字键 1-9 的「点击」= 反射给目标写 clickedThisFrame=true，
    ///     下一帧 WaitClick 的循环即消费。**不用 SendInput 模拟鼠标**。
    /// </summary>
    internal static class Hotspots
    {
        private const string HotspotsTag = "hotspots";

        private static IScriptPlayer _player;
        private static bool _attached;
        private static readonly List<string> _pendingIds = new List<string>();

        // 反射缓存（只查一次）
        private static FieldInfo _registryField;
        private static FieldInfo _clickedField;
        private static bool _probed;

        public static bool IsWaiting { get { return _pendingIds.Count > 0; } }

        public static void Attach()
        {
            if (_attached) return;
            try
            {
                _player = Engine.GetService<IScriptPlayer>();
                _player.OnCommandExecutionStart += OnCommandExecutionStart;
                _player.OnCommandExecutionFinish += OnCommandExecutionFinish;
                _player.OnStop += OnScriptStop;
                _attached = true;
                Plugin.Log.LogInfo("[Hotspots] 已挂载（WaitClick 命令钩子）。");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[Hotspots] Attach 失败: " + e);
            }
        }

        public static void Detach()
        {
            if (!_attached) return;
            try { if (_player != null) _player.OnCommandExecutionStart -= OnCommandExecutionStart; } catch { }
            try { if (_player != null) _player.OnCommandExecutionFinish -= OnCommandExecutionFinish; } catch { }
            try { if (_player != null) _player.OnStop -= OnScriptStop; } catch { }
            _attached = false;
            ClearPending();
        }

        private static void OnScriptStop(Script _)
        {
            if (_pendingIds.Count > 0) ClearPending();
        }

        private static void OnCommandExecutionFinish(Command command)
        {
            if (command is CustomCommands.WaitClick && _pendingIds.Count > 0)
            {
                ClearPending();
            }
        }

        private static void ClearPending()
        {
            _pendingIds.Clear();
            Repeat.Drop(HotspotsTag);
        }

        internal static string LabelOf(string id)
        {
            return GameLogic.HotspotLabelOf(id);
        }

        private static bool IsAlreadyClicked(ICustomVariableManager vars, string id)
        {
            if (vars == null || string.IsNullOrEmpty(id)) return false;
            string name = "Clicked_" + id;
            if (!vars.VariableExists(name)) return false;
            var val = vars.GetVariableValue(name);
            return val.Type == CustomVariableValueType.Boolean && val.Boolean;
        }

        private static void OnCommandExecutionStart(Command command)
        {
            try
            {
                var wait = command as CustomCommands.WaitClick;
                if (wait == null) return;

                ClearPending();

                // TargetIds：public StringListParameter（WaitClick.cs 实查）
                var ids = wait.TargetIds != null ? wait.TargetIds.ToReadOnlyList() : null;
                bool once = Command.Assigned(wait.Once) && wait.Once.Value;
                ICustomVariableManager vars = once && Engine.Initialized
                    ? Engine.GetService<ICustomVariableManager>()
                    : null;

                if (ids != null)
                {
                    for (int i = 0; i < ids.Count; i++)
                    {
                        string id = ids[i];
                        if (string.IsNullOrWhiteSpace(id)) continue;
                        // 与 WaitClick.Execute 保持一致：once:true 时跳过已点击项，
                        // 防止把已消耗的旧热点排在前面导致按下后游戏不响应（软锁）。
                        if (once && IsAlreadyClicked(vars, id)) continue;
                        if (once && !nysec.UI.ClickAdvanceTarget.Exists(id)) continue;
                        _pendingIds.Add(id);
                    }
                }
                if (_pendingIds.Count == 0) return;
                if (Plugin.CfgReadHotspots != null && !Plugin.CfgReadHotspots.Value) return;

                int max = Math.Min(_pendingIds.Count, 9);
                var sb = new StringBuilder();
                sb.Append("等待场景点击：可用热点 ").Append(_pendingIds.Count).Append(" 个，");
                for (int i = 0; i < max; i++)
                {
                    if (i > 0) sb.Append('，');
                    string hid = _pendingIds[i];
                    string hlabel = LabelOf(hid);
                    string hover = ReadHoverForId(hid);
                    sb.Append(i + 1).Append(' ').Append(hlabel);
                    if (!string.IsNullOrEmpty(hover) && !string.Equals(hover, hlabel, StringComparison.Ordinal))
                        sb.Append("「").Append(hover).Append("」");
                }
                sb.Append("。按 1 到 ").Append(max).Append(" 键触发，或用鼠标点击画面。");
                // 不打断正在念的上一句台词，且推入重读优先项以便按退格重听
                Repeat.Push(sb.ToString(), HotspotsTag, false);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Hotspots] OnCommandExecutionStart 异常: " + e.Message);
            }
        }

        /// <summary>
        /// 数字键 1-9 → 触发对应热点（仅在 WaitClick 等待期间有效）。
        /// 返回 true 表示这次按键归热点（Plugin 据此决定要不要再问 InWorld）。
        /// </summary>
        public static bool HandleDigit(int n)
        {
            if (_pendingIds.Count == 0) return false;
            if (Plugin.CfgReadHotspots != null && !Plugin.CfgReadHotspots.Value) return false;
            if (n < 1 || n > _pendingIds.Count || n > 9) return false;

            string id = _pendingIds[n - 1];
            string label = LabelOf(id);
            if (ForceClick(id))
            {
                // 单击即推进 WaitClick，其余 id 不再等待
                ClearPending();
                Repeat.Say("已点击热点 " + label + "。", true);
            }
            else
            {
                Repeat.Say("热点 " + label + " 当前不可点。", true);
            }
            return true;
        }

        private static string ReadHoverForId(string id)
        {
            try
            {
                EnsureProbed();
                if (_registryField == null) return "";
                var registry = _registryField.GetValue(null) as Dictionary<string, List<nysec.UI.ClickAdvanceTarget>>;
                if (registry == null) return "";
                List<nysec.UI.ClickAdvanceTarget> list;
                if (!registry.TryGetValue(id, out list) || list == null) return "";
                for (int i = 0; i < list.Count; i++)
                {
                    var tgt = list[i];
                    if (tgt != null && tgt.isActiveAndEnabled)
                    {
                        string h = HoverText.ReadFor(tgt.gameObject);
                        if (!string.IsNullOrEmpty(h)) return h;
                    }
                }
            }
            catch { }
            return "";
        }

        private static void EnsureProbed()
        {
            if (_probed) return;
            _probed = true;
            Type t = typeof(nysec.UI.ClickAdvanceTarget);
            _registryField = t.GetField("registry", BindingFlags.NonPublic | BindingFlags.Static);
            _clickedField = t.GetField("clickedThisFrame", BindingFlags.NonPublic | BindingFlags.Instance);
        }

        private static bool ForceClick(string id)
        {
            try
            {
                EnsureProbed();
                // 公共 API 先验存在性（Exists 是 public static，实查）
                if (!nysec.UI.ClickAdvanceTarget.Exists(id)) return false;
                if (_registryField == null || _clickedField == null) return false;

                var registry = _registryField.GetValue(null) as Dictionary<string, List<nysec.UI.ClickAdvanceTarget>>;
                if (registry == null) return false;
                List<nysec.UI.ClickAdvanceTarget> list;
                if (!registry.TryGetValue(id, out list) || list == null) return false;

                for (int i = 0; i < list.Count; i++)
                {
                    var tgt = list[i];
                    if (tgt != null && tgt.isActiveAndEnabled)
                    {
                        _clickedField.SetValue(tgt, true);   // = OnMouseDown 干的事
                        return true;
                    }
                }
                return false;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Hotspots] ForceClick 异常: " + e.Message);
                return false;
            }
        }
    }
}
