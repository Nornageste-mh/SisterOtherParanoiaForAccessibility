using System;
using System.Collections.Generic;
using System.Text;
using Naninovel;
using Naninovel.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SisterOtherParanoiaA11y
{
    /// <summary>
    /// 无模式原生焦点补全与朗读（L3，遵循 Framework 0.2.7.2 第 0 条纪律 B/C 路线）：
    ///
    /// 核心原则：
    ///   1. **无模式开关**：不需要先按任何补丁热键进入「导航模式」。只要游戏打开了
    ///      可交互的 CustomUI（标题菜单、存读档、设置、确认框、蜘蛛网、商店、手机、
    ///      人物选择、画面调查、读心输入等），方向键直接移动原生焦点、回车/空格直接激活；
    ///      普通剧情期间不拦截输入，空格/回车照常推进剧情。
    ///   2. **走游戏原生焦点与提交**：所有选中态统一写入 EventSystem.SetSelectedGameObject
    ///      （同步触发游戏自己的 UIButtonFocusNoise / 高亮态 / 音效），激活走
    ///      ExecuteEvents.submitHandler / onClick，不合成键鼠输入、不自绘覆盖层。
    ///   3. **浏览 / 激活分离**：焦点移动只做只读朗读，绝不自动激活。
    ///   4. **干净生命周期**：UI 关闭或模组销毁时清掉本模块设置的焦点，不跨模态抢焦点。
    /// </summary>
    internal static class NativeFocus
    {
        // 非交互 / 开发者调试 UI（不抢焦点、不作为交互界面接管方向键）
        private static readonly HashSet<string> IgnoredUis = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "SceneAssistantUI", "ScriptNavigatorUI", "ExternalScriptsUI",
            "LoadingUI", "BlackSideUI", "HiyakawaFlow", "CreditsVideoUI",
            "CustomFullPrinter", "CustomFullPrinter_Botan3", "CustomFullPrinter_center",
            "Dialogue", "Fullscreen", "Wide", "Chat", "DropFullPrinter",
            "RashomonPrinter", "RashomonPrinter2", "CenterFullscreen", "SearchPrinter",
            "ControlPanel", "TipToastUI", "ContinueInputUI", "ClickThroughPanel",
        };

        private static bool _attached;
        private static IUIManager _uiMgr;
        private static CustomUI _activeUi;
        private static readonly List<Selectable> _items = new List<Selectable>();
        private static GameObject _lastAnnouncedGo;
        private static GameObject _selectedByUs;
        private static int _lastUiId;
        private static float _nextRefreshAt;
        private static bool _inputBlocked;
        private static bool _processBeforeBlock;

        // 退出二次确认状态（与 UiNav 对齐：确认悬而未决时按任意其它键取消）
        private static Selectable _quitArmed;
        private static float _quitArmedAt;
        private const float QuitTimeoutSeconds = 8f;

        /// <summary>当前是否正处于可交互 UI 的无模式焦点接管期。</summary>
        public static bool IsActive { get { return _activeUi != null && _items.Count > 0; } }

        /// <summary>当前原生 EventSystem 选中的控件（供诊断与 E2E 读取）。</summary>
        public static Selectable CurrentItem
        {
            get
            {
                var es = EventSystem.current;
                if (es == null || es.currentSelectedGameObject == null) return null;
                return es.currentSelectedGameObject.GetComponent<Selectable>();
            }
        }

        public static string ActiveUiName
        {
            get { return _activeUi != null ? _activeUi.gameObject.name : ""; }
        }

        public static int ItemCount { get { return _items.Count; } }

        public static void Attach()
        {
            if (_attached) return;
            try
            {
                _uiMgr = Engine.GetService<IUIManager>();
                _attached = true;
                Plugin.Log.LogInfo("[NativeFocus] 已挂载（无模式原生 EventSystem 焦点补全与朗读）。");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[NativeFocus] Attach 失败: " + e);
            }
        }

        public static void Detach()
        {
            if (!_attached) return;
            _attached = false;
            RestoreInputBlock();
            ReleaseOurSelection();
            _activeUi = null;
            _items.Clear();
            _lastAnnouncedGo = null;
            _lastUiId = 0;
            ClearQuitConfirm();
            _uiMgr = null;
        }

        public static void Update()
        {
            if (!_attached || !Engine.Initialized) return;
            if (Plugin.CfgNativeFocus != null && !Plugin.CfgNativeFocus.Value)
            {
                if (_activeUi != null) ResetState();
                return;
            }
            // 若玩家手动开启了遗留 UiNav 导航模式，礼让给 UiNav
            if (UiNav.Active)
            {
                RestoreInputBlock();
                return;
            }

            // 1) 定位当前最上层的可见交互 CustomUI（每 0.15s 或 UI 失活时刷新，避免每帧 FindObjects）
            bool needRefresh = Time.unscaledTime >= _nextRefreshAt ||
                               _activeUi == null || !_activeUi.gameObject.activeInHierarchy || !_activeUi.Visible;
            if (needRefresh)
            {
                _nextRefreshAt = Time.unscaledTime + 0.15f;
                RefreshActiveUi();
            }

            // 2) 若当前无交互 UI，释放焦点与输入阻塞，交回游戏正常推剧情
            if (_activeUi == null || _items.Count == 0)
            {
                if (_lastUiId != 0) ResetState();
                // 即使无交互 UI，若游戏自己选中了某个控件（如选项按钮），仍朗读焦点变化
                PollPassiveSelection();
                return;
            }

            // 3) 若正在等 @waitClick 或选项，交互让位给数字键（不拦截）
            if (Choices.HasChoices || Hotspots.IsWaiting)
            {
                RestoreInputBlock();
                return;
            }

            // 4) 交互 UI 期间暂停 Naninovel Continue 推进，防空格/回车既激活按钮又推进剧情
            EnsureInputBlocked();

            // 5) 确保原生 EventSystem 落在当前 UI 的某个有效控件上
            var es = EventSystem.current;
            if (es == null) return;

            Selectable cur = CurrentItem;
            int idx = cur != null ? _items.IndexOf(cur) : -1;
            if (idx < 0)
            {
                SelectItem(0, announcePanelHeader: _lastUiId != _activeUi.GetInstanceID());
                _lastUiId = _activeUi.GetInstanceID();
                return;
            }
            _lastUiId = _activeUi.GetInstanceID();

            // 6) 若当前焦点在正在编辑的输入框里：除 Esc 取消聚焦外，按键交给输入框打字
            var inf = cur as TMP_InputField;
            if (inf != null && inf.isFocused)
            {
                if (KeyEdge.Pressed(KeyCode.Escape))
                {
                    inf.DeactivateInputField();
                    Repeat.Say("已退出输入框编辑。", true);
                }
                else if (KeyEdge.Pressed(KeyCode.DownArrow) || KeyEdge.Pressed(KeyCode.Tab))
                {
                    inf.DeactivateInputField();
                    SelectItem((idx + 1) % _items.Count, false);
                }
                return;
            }

            // 7) 退出确认悬而未决时：8 秒超时或按除回车/空格外的任意键取消
            if (_quitArmed != null)
            {
                if (Time.unscaledTime - _quitArmedAt > QuitTimeoutSeconds)
                {
                    ClearQuitConfirm();
                }
                else if (Input.anyKeyDown &&
                         !KeyEdge.Pressed(KeyCode.Return) &&
                         !KeyEdge.Pressed(KeyCode.KeypadEnter) &&
                         !KeyEdge.Pressed(KeyCode.Space))
                {
                    ClearQuitConfirm();
                }
            }

            // 8) 方向键 / Home / End 移动原生 EventSystem 焦点（无模式，随时可用）
            if (KeyEdge.Pressed(KeyCode.DownArrow))
            {
                SelectItem((idx + 1) % _items.Count, false);
                return;
            }
            if (KeyEdge.Pressed(KeyCode.UpArrow))
            {
                SelectItem((idx - 1 + _items.Count) % _items.Count, false);
                return;
            }
            if (KeyEdge.Pressed(KeyCode.Home))
            {
                SelectItem(0, false);
                return;
            }
            if (KeyEdge.Pressed(KeyCode.End))
            {
                SelectItem(_items.Count - 1, false);
                return;
            }

            // 9) 左右键：滑条调值；非滑条时切换上下项
            var sl = cur as Slider;
            if (sl != null)
            {
                if (KeyEdge.Pressed(KeyCode.LeftArrow) || KeyEdge.Pressed(KeyCode.RightArrow))
                {
                    float dir = KeyEdge.Pressed(KeyCode.RightArrow) ? 1f : -1f;
                    float step = sl.wholeNumbers ? 1f : (sl.maxValue - sl.minValue) * 0.05f;
                    if (step <= 0f) step = 0.05f;
                    sl.value = Mathf.Clamp(sl.value + dir * step, sl.minValue, sl.maxValue);
                    Repeat.Say(DescribeItem(cur, idx), true);
                    return;
                }
            }
            else
            {
                if (KeyEdge.Pressed(KeyCode.RightArrow)) { SelectItem((idx + 1) % _items.Count, false); return; }
                if (KeyEdge.Pressed(KeyCode.LeftArrow)) { SelectItem((idx - 1 + _items.Count) % _items.Count, false); return; }
            }

            // 10) 回车 / 空格：激活当前原生选中项（走游戏原生 submit / onClick）
            if (KeyEdge.Pressed(KeyCode.Return) || KeyEdge.Pressed(KeyCode.KeypadEnter) || KeyEdge.Pressed(KeyCode.Space))
            {
                ActivateCurrent(cur, idx);
                return;
            }

            // 11) 若鼠标或游戏自己把 EventSystem 焦点移到了另一项，同步朗读
            if (cur.gameObject != _lastAnnouncedGo)
            {
                _lastAnnouncedGo = cur.gameObject;
                Repeat.Say(DescribeItem(cur, idx), true);
            }
        }

        // ==================== UI 与焦点发现 ====================

        private static void RefreshActiveUi()
        {
            CustomUI bestUi = null;
            int bestPriority = int.MaxValue;
            int bestOrder = int.MinValue;
            var bestItems = new List<Selectable>();

            try
            {
                var all = UnityEngine.Object.FindObjectsByType<CustomUI>(FindObjectsSortMode.None);
                for (int i = 0; i < all.Length; i++)
                {
                    var ui = all[i];
                    if (ui == null || !ui.isActiveAndEnabled || !ui.Visible) continue;
                    string uiName = ui.gameObject.name;
                    if (IsIgnoredUi(uiName)) continue;

                    // 若祖先 CanvasGroup 不可交互或透明隐藏，跳过
                    if (!IsGroupInteractable(ui.transform)) continue;

                    var items = CollectSelectables(ui);
                    if (items.Count == 0) continue;

                    int prio = UiNav.GameGroupPriority(ui.transform);
                    var canvas = ui.GetComponentInParent<Canvas>();
                    int order = canvas != null ? canvas.sortingOrder : 0;
                    // 模态确认框 / 读心输入始终最高优先级
                    if (ui.ModalUI && prio > 15) prio = 15;

                    bool better = bestUi == null
                        || prio < bestPriority
                        || (prio == bestPriority && order > bestOrder);
                    if (better)
                    {
                        bestUi = ui;
                        bestPriority = prio;
                        bestOrder = order;
                        bestItems = items;
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[NativeFocus] 扫描 CustomUI 异常: " + e.Message);
            }

            _activeUi = bestUi;
            _items.Clear();
            if (bestItems.Count > 0) _items.AddRange(bestItems);
        }

        private static bool IsIgnoredUi(string name)
        {
            if (string.IsNullOrEmpty(name)) return true;
            if (IgnoredUis.Contains(name)) return true;
            if (name.IndexOf("Printer", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (name.IndexOf("Choice", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static bool IsGroupInteractable(Transform t)
        {
            var groups = t.GetComponentsInParent<CanvasGroup>(true);
            for (int i = 0; i < groups.Length; i++)
            {
                if (groups[i] != null && (!groups[i].interactable || groups[i].alpha < 0.05f))
                    return false;
            }
            return true;
        }

        private static List<Selectable> CollectSelectables(CustomUI ui)
        {
            var list = new List<Selectable>();
            var sels = ui.GetComponentsInChildren<Selectable>(false);
            for (int i = 0; i < sels.Length; i++)
            {
                var s = sels[i];
                if (s == null || !s.isActiveAndEnabled || !s.interactable) continue;
                if (s is Scrollbar) continue;
                if (IsExcludedByConfig(s.transform)) continue;
                if (!IsGroupInteractable(s.transform)) continue;
                list.Add(s);
            }

            // 稳定排序：优先正常交互项，锁定提示/标题彩蛋排后；同优先级按屏幕上下左右
            bool isTitle = ui.gameObject.name.Equals("TitleUI", StringComparison.OrdinalIgnoreCase);
            list.Sort((a, b) =>
            {
                int pa = ItemSortWeight(a, isTitle);
                int pb = ItemSortWeight(b, isTitle);
                if (pa != pb) return pa.CompareTo(pb);
                return CompareScreenPos(a, b);
            });
            return list;
        }

        private static int ItemSortWeight(Selectable s, bool isTitle)
        {
            string n = s.gameObject.name;
            if (n.Equals("ParentLockedFeedback", StringComparison.OrdinalIgnoreCase)) return 50;
            if (isTitle && n.Equals("Object1", StringComparison.OrdinalIgnoreCase)) return 60;
            if (s is TMP_InputField) return 0;
            return 10;
        }

        private static readonly Vector3[] _corners = new Vector3[4];

        private static int CompareScreenPos(Selectable a, Selectable b)
        {
            try
            {
                var rta = a.transform as RectTransform;
                var rtb = b.transform as RectTransform;
                if (rta == null || rtb == null) return 0;
                rta.GetWorldCorners(_corners);
                int rowA = Mathf.RoundToInt(Mathf.Max(_corners[1].y, _corners[2].y) / 4f);
                float leftA = Mathf.Min(_corners[0].x, _corners[1].x);
                rtb.GetWorldCorners(_corners);
                int rowB = Mathf.RoundToInt(Mathf.Max(_corners[1].y, _corners[2].y) / 4f);
                float leftB = Mathf.Min(_corners[0].x, _corners[1].x);
                if (rowA != rowB) return rowB.CompareTo(rowA);
                if (Mathf.Abs(leftA - leftB) > 0.01f) return leftA.CompareTo(leftB);
            }
            catch { }
            return a.GetInstanceID().CompareTo(b.GetInstanceID());
        }

        private static bool IsExcludedByConfig(Transform t)
        {
            string cfg = Plugin.CfgExcludeNames != null ? Plugin.CfgExcludeNames.Value : "";
            if (string.IsNullOrEmpty(cfg)) return false;
            string[] wants = cfg.Split(new char[] { ',', '，' });
            for (Transform cur = t; cur != null; cur = cur.parent)
            {
                string name = cur.name ?? "";
                for (int i = 0; i < wants.Length; i++)
                {
                    string w = wants[i].Trim();
                    if (w.Length > 0 && string.Equals(name, w, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            return false;
        }

        // ==================== 焦点移动与激活 ====================

        private static void SelectItem(int index, bool announcePanelHeader)
        {
            if (index < 0 || index >= _items.Count) return;
            var target = _items[index];
            if (target == null) return;

            ClearQuitConfirm();
            var es = EventSystem.current;
            if (es != null)
            {
                try
                {
                    es.SetSelectedGameObject(target.gameObject);
                    _selectedByUs = target.gameObject;
                }
                catch { }
            }
            _lastAnnouncedGo = target.gameObject;

            string desc = DescribeItem(target, index);
            if (announcePanelHeader && _activeUi != null)
            {
                string uiLabel = UiNav.GameGroupName(_activeUi.transform);
                if (string.IsNullOrEmpty(uiLabel)) uiLabel = "界面";
                // 不打断正在念的台词或刚播出的启动提示
                Repeat.Say(uiLabel + "，共 " + _items.Count + " 项。" + desc, false);
            }
            else
            {
                Repeat.Say(desc, true);
            }
        }

        private static void ActivateCurrent(Selectable cur, int idx)
        {
            if (cur == null) return;

            // 退出二次确认
            if (NeedsQuitConfirm(cur))
            {
                if (_quitArmed == cur && Time.unscaledTime - _quitArmedAt <= QuitTimeoutSeconds)
                {
                    ClearQuitConfirm();
                }
                else
                {
                    _quitArmed = cur;
                    _quitArmedAt = Time.unscaledTime;
                    Repeat.Say("这是退出游戏。再按一次回车或空格确认退出，按别的键取消。", true);
                    return;
                }
            }

            string label = LabelOf(cur);

            // 输入框：进入原生编辑状态
            var inf = cur as TMP_InputField;
            if (inf != null)
            {
                inf.ActivateInputField();
                Repeat.Say("已进入编辑：" + label + "，请输入文字，按向下键或 Esc 结束编辑。", true);
                return;
            }

            // 走游戏原生 Button.onClick / ExecuteEvents.submitHandler
            try
            {
                var btn = cur as Button;
                if (btn != null)
                {
                    Repeat.Say("已激活 " + label, false);
                    btn.onClick.Invoke();
                }
                else
                {
                    var es = EventSystem.current;
                    if (es != null)
                    {
                        Repeat.Say("已激活 " + label, false);
                        ExecuteEvents.Execute(cur.gameObject, new BaseEventData(es), ExecuteEvents.submitHandler);
                    }
                }
                // 激活后尽快重扫，防止 UI 已关闭仍滞留旧焦点
                _nextRefreshAt = Time.unscaledTime + 0.05f;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[NativeFocus] 激活异常: " + e.Message);
            }
        }

        private static bool NeedsQuitConfirm(Selectable s)
        {
            if (Plugin.CfgQuitConfirm != null && !Plugin.CfgQuitConfirm.Value) return false;
            string cfg = Plugin.CfgQuitNames != null ? Plugin.CfgQuitNames.Value : "";
            if (string.IsNullOrWhiteSpace(cfg)) return false;
            string name = s.gameObject.name;
            string[] parts = cfg.Split(new char[] { ',', '，' });
            for (int i = 0; i < parts.Length; i++)
            {
                string w = parts[i].Trim();
                if (w.Length > 0 && string.Equals(name, w, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static void ClearQuitConfirm()
        {
            _quitArmed = null;
            _quitArmedAt = 0f;
        }

        // ==================== 标签与状态 ====================

        private static string DescribeItem(Selectable s, int idx)
        {
            string label = LabelOf(s);
            string kind = s is TMP_InputField ? "输入框"
                : s is Slider ? "滑条"
                : s is Toggle ? "开关"
                : s is TMP_Dropdown ? "下拉选择"
                : "按钮";

            var sb = new StringBuilder();
            sb.Append(label).Append("，").Append(kind);

            // 若按钮绑定了悬停描述（EventTrigger PointerEnter → PlayScript @print {T_...}），
            // 直接读取本地化文本并随焦点朗读，不模拟鼠标悬停。
            string hover = HoverText.ReadFor(s.gameObject);
            if (!string.IsNullOrEmpty(hover) && !string.Equals(hover, label, StringComparison.Ordinal))
            {
                sb.Append("：「").Append(hover).Append("」");
            }

            var sl = s as Slider;
            if (sl != null)
            {
                float span = sl.maxValue - sl.minValue;
                if (sl.wholeNumbers || span <= 0f) sb.Append("，").Append(sl.value.ToString("0"));
                else sb.Append("，").Append(Mathf.RoundToInt((sl.value - sl.minValue) / span * 100f)).Append("%");
            }
            else if (s is Toggle tg)
            {
                sb.Append(tg.isOn ? "，已开启" : "，已关闭");
            }
            else if (s is TMP_InputField inf)
            {
                sb.Append(string.IsNullOrEmpty(inf.text) ? "，当前为空" : "，内容：" + inf.text);
            }
            else if (s is TMP_Dropdown dd && dd.options != null && dd.value >= 0 && dd.value < dd.options.Count)
            {
                sb.Append("，当前：").Append(TextProc.Clean(dd.options[dd.value].text));
            }

            if (_items.Count > 1)
                sb.Append("。").Append(idx + 1).Append(" / ").Append(_items.Count);
            return sb.ToString();
        }

        private static string LabelOf(Selectable s)
        {
            if (s == null) return "控件";
            // 1) 优先读取控件自身子树里非噪声的可见本地化文本（TMP_Text）
            try
            {
                var texts = s.GetComponentsInChildren<TMP_Text>(false);
                var parts = new List<string>();
                for (int i = 0; i < texts.Length && parts.Count < 3; i++)
                {
                    var t = texts[i];
                    if (t == null || string.IsNullOrWhiteSpace(t.text)) continue;
                    string c = TextProc.Clean(t.text);
                    if (string.IsNullOrWhiteSpace(c) || UiNav.GameTextIsNoise(c)) continue;
                    if (!parts.Contains(c)) parts.Add(c);
                }
                if (parts.Count > 0) return string.Join(" ", parts);
            }
            catch { }

            // 2) 其次调用逐作层中文标签映射（无文本的纯图热点 / 图标按钮）
            string mapped = UiNav.GameLabelOf(s);
            if (!string.IsNullOrEmpty(mapped)) return mapped;
            return "按钮";
        }

        private static void PollPassiveSelection()
        {
            var es = EventSystem.current;
            if (es == null) return;
            var go = es.currentSelectedGameObject;
            if (go == null) { _lastAnnouncedGo = null; return; }
            if (go == _lastAnnouncedGo) return;
            var s = go.GetComponent<Selectable>();
            if (s == null) return;
            // 跳过选项按钮（由 Choices.cs 专门播报）
            if (s.GetComponent<ChoiceHandlerButton>() != null) return;
            _lastAnnouncedGo = go;
            Repeat.Say(LabelOf(s), true);
        }

        private static void ResetState()
        {
            RestoreInputBlock();
            ReleaseOurSelection();
            _activeUi = null;
            _items.Clear();
            _lastAnnouncedGo = null;
            _lastUiId = 0;
            ClearQuitConfirm();
        }

        private static void ReleaseOurSelection()
        {
            try
            {
                var es = EventSystem.current;
                if (es != null && _selectedByUs != null && es.currentSelectedGameObject == _selectedByUs)
                {
                    es.SetSelectedGameObject(null);
                }
            }
            catch { }
            _selectedByUs = null;
        }

        private static void EnsureInputBlocked()
        {
            if (_inputBlocked) return;
            try
            {
                var input = Engine.GetService<IInputManager>();
                if (input == null) return;
                _processBeforeBlock = input.ProcessInput;
                input.ProcessInput = false;
                _inputBlocked = true;
            }
            catch { }
        }

        private static void RestoreInputBlock()
        {
            if (!_inputBlocked) return;
            try
            {
                var input = Engine.GetService<IInputManager>();
                if (input != null && !input.ProcessInput)
                    input.ProcessInput = _processBeforeBlock;
            }
            catch { }
            _inputBlocked = false;
        }
    }
}
