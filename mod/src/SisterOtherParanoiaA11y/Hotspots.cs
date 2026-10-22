using System;
using System.Collections.Generic;
using System.Reflection;
using Naninovel;

namespace SisterOtherParanoiaA11y
{
    /// <summary>
    /// 本作特有形态①：场景热点点击（@waitClick 命令）。
    ///
    /// WaitClick（CustomCommands\WaitClick.cs 反编译实查，[CommandAlias("waitClick")]）：
    ///   · Execute 里 Engine.GetService&lt;IInputManager&gt;().ProcessInput = false
    ///     （禁用 Naninovel 自己的输入，finally 恢复）
    ///   · 每帧 UniTask.Yield 循环，等 ClickAdvanceTarget.ConsumeAnyClick(id)（任意
    ///     目标被点）或鼠标按下命中 AnyContainsScreenPoint
    ///   · 命中后把点击到的 id 写进 ResultVariable；once 时写 "Clicked_"+id=true
    ///
    /// 键盘通路（本作实查 nysec.UI\ClickAdvanceTarget.cs）：
    ///   · private static Dictionary&lt;string, List&lt;ClickAdvanceTarget&gt;&gt; registry —— id → 目标
    ///   · private bool clickedThisFrame —— OnMouseDown 置位，ConsumeClick 消费
    ///   · 因此数字键 1-9 的「点击」= 反射给目标写 clickedThisFrame=true，
    ///     下一帧 WaitClick 的循环即消费。**不用 SendInput 模拟鼠标**（旧模组
    ///     ClickAssist 的做法），不依赖鼠标坐标、不碰 Win32。
    ///
    /// 铁律：registry / clickedThisFrame 是 private 成员 —— 这类**互操作事实**
    /// 允许写进代码（流水线 §7：方法名 / 字段名属于实查事实，不是剧透），
    /// 名字全部来自反编译实查，不猜。
    /// </summary>
    internal static class Hotspots
    {
        private static IScriptPlayer _player;
        private static bool _attached;
        private static readonly List<string> _pendingIds = new List<string>();

        // 反射缓存（只查一次）
        private static FieldInfo _registryField;
        private static FieldInfo _clickedField;
        private static bool _probed;

        public static void Attach()
        {
            if (_attached) return;
            try
            {
                _player = Engine.GetService<IScriptPlayer>();
                _player.OnCommandExecutionStart += OnCommandExecutionStart;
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
            _attached = false;
            _pendingIds.Clear();
        }

        private static void OnCommandExecutionStart(Command command)
        {
            try
            {
                var wait = command as CustomCommands.WaitClick;
                if (wait == null) return;

                _pendingIds.Clear();
                // TargetIds：public StringListParameter（WaitClick.cs:16 实查）
                var ids = wait.TargetIds != null ? wait.TargetIds.ToReadOnlyList() : null;
                if (ids != null)
                {
                    for (int i = 0; i < ids.Count; i++)
                    {
                        string id = ids[i];
                        if (!string.IsNullOrWhiteSpace(id)) _pendingIds.Add(id);
                    }
                }
                if (_pendingIds.Count == 0) return;
                if (Plugin.CfgReadHotspots != null && !Plugin.CfgReadHotspots.Value) return;

                int max = Math.Min(_pendingIds.Count, 9);
                Speech.Speak("等待场景点击：可用热点 " + _pendingIds.Count + " 个，按 1 到 " + max + " 键触发，"
                    + "或用鼠标点击画面。", true);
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
            if (n < 1 || n > _pendingIds.Count || n > 9) return false;  // 范围外交给别人（选项优先在 Plugin 里判）

            string id = _pendingIds[n - 1];
            if (ForceClick(id))
            {
                // 单击即推进 WaitClick，其余 id 不再等待
                _pendingIds.Clear();
                Speech.Speak("已点击热点 " + id + "。", true);
            }
            else
            {
                Speech.Speak("热点 " + id + " 当前不可点。", true);
            }
            return true;
        }

        private static bool ForceClick(string id)
        {
            try
            {
                if (!_probed)
                {
                    _probed = true;
                    Type t = typeof(nysec.UI.ClickAdvanceTarget);
                    _registryField = t.GetField("registry", BindingFlags.NonPublic | BindingFlags.Static);
                    _clickedField = t.GetField("clickedThisFrame", BindingFlags.NonPublic | BindingFlags.Instance);
                }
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
