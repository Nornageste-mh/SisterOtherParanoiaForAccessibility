using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace SopA11yE2E
{
    /// <summary>
    /// 完整无障碍通关驱动（纯通过模组语音与键盘通路游玩全作，不跳过剧情、不绕过游戏机制）：
    ///   · 仅通过 VInput（导航组合键 / 方向键 / PageDown / 回车 / 数字键 1-9 / 退格）
    ///     与 Nano.Continue() 推进；
    ///   · 实时记录走过的剧本、完成的选项/热点/世界物件/交互面板；
    ///   · 同时做无障碍质量审计：检测英文标识符泄漏、泛称「面板」回退与卡死点。
    /// </summary>
    internal sealed class PlaythroughDriver
    {
        private enum Mode
        {
            WaitEngine,
            WaitStartup,
            TitleStart,
            Play,
            NavAct,
            Done,
        }

        private Mode _mode = Mode.WaitEngine;
        private float _t0 = -1f;
        private float _modeAt;
        private float _nextActionAt;
        private float _lastProgressAt;
        private float _lastContinueAt;
        private float _lastDigitAt;
        private bool _done;
        private bool _resultWritten;
        private string _error;

        private readonly List<string> _allSpeech = new List<string>();
        private readonly List<string> _scriptsVisited = new List<string>();
        private readonly HashSet<string> _scriptsSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _englishLeaks = new List<string>();
        private readonly Dictionary<string, int> _uiClickCursor = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        private string _lastScript = "";
        private int _dialogueLines;
        private int _choicesCompleted;
        private int _hotspotsCompleted;
        private int _inWorldCompleted;
        private int _uiActivations;
        private int _sceneCuesHeard;
        private int _genericPanelCount;
        private int _continueClicks;
        private bool _startupHintHeard;
        private bool _repeatVerified;
        private bool _reachedEnding;
        private bool _reachedEnding2;
        private bool _returnedToTitleAfterEnding;
        private bool _reachedGrand;
        private bool _reachedCredits;

        // NavAct 状态
        private bool _navEntered;
        private int _navSteps;
        private int _navGroupHops;
        private int _navTargetIdx;
        private bool _navInputFilled;
        private bool _uiCuePending;
        private string _lastInWorldSpeech = "";
        private int _igusaWindowTry;
        private int _inworldRetryDigit = 1;
        private int _choiceDigit = 1;
        private string _lastNavItem = "";
        private int _sameNavItem;
        private int _repeatSpeechBase;
        private float _repeatAt;

        private float Now { get { return Time.realtimeSinceStartup; } }
        private float TimeLimit { get { return Env.F("SOP_E2E_TIME_LIMIT", 1200f); } }

        // 对话框控制栏按钮：在剧情卡住需要点调查界面时应跳过这些控制栏按钮
        private static readonly HashSet<string> ControlBarButtons = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "SkipButton", "TitleButton", "HideButton", "TipsButton", "LoadButton",
            "LogButton", "SaveButton", "SettingsButton", "AutoPlayButton",
            "QuickLoadButton", "QuickSaveButton", "CloseButton", "ReturnButton",
            "ExitButton", "ContinueButton", "GalleryButton", "SoundGalleryButton",
            "ExternalScriptsButton", "CreditButton", "ParentLockedFeedback",
        };

        private static readonly string[] EnglishLeakMarkers =
        {
            "SkipButton", "TitleButton", "NewGameButton", "ExitButton", "LoadButton",
            "SaveButton", "SettingsButton", "Bad_Person", "Object1", "Object2",
            "CustomFullPrinter", "TitleUI", "SpiderUI", "HiyakawaInputUI",
        };

        public void Tick()
        {
            if (_done) return;
            try
            {
                if (_t0 < 0f)
                {
                    _t0 = Now;
                    _modeAt = _t0;
                    _lastProgressAt = _t0;
                    Paths.Log("[PLAY] 完整无障碍通关驱动启动；时限 " + TimeLimit.ToString("0") + "s");
                }

                VInput.Release();
                PumpSpeech();
                TrackScript();

                if (Now - _t0 > TimeLimit)
                {
                    Fail("通关超时（" + TimeLimit.ToString("0") + "s），最后剧本=" + _lastScript);
                    return;
                }

                switch (_mode)
                {
                    case Mode.WaitEngine: StepWaitEngine(); break;
                    case Mode.WaitStartup: StepWaitStartup(); break;
                    case Mode.TitleStart: StepTitleStart(); break;
                    case Mode.Play: StepPlay(); break;
                    case Mode.NavAct: StepNavAct(); break;
                    case Mode.Done: StepDone(); break;
                }
            }
            catch (Exception e)
            {
                Fail("Tick 异常：" + e);
            }
        }

        private void PumpSpeech()
        {
            var recs = SpeechLog.ReadNew();
            for (int i = 0; i < recs.Count; i++)
            {
                string t = recs[i].Text;
                if (string.IsNullOrEmpty(t)) continue;
                _allSpeech.Add(t);
                _lastProgressAt = Now;

                if (t.IndexOf("无障碍补丁已加载", StringComparison.Ordinal) >= 0) _startupHintHeard = true;
                if (t.IndexOf("已选择：", StringComparison.Ordinal) >= 0)
                {
                    _choicesCompleted++;
                    _choiceDigit = 1;
                }
                if (t.IndexOf("未解锁", StringComparison.Ordinal) >= 0 && t.IndexOf("第 ", StringComparison.Ordinal) >= 0)
                {
                    _choiceDigit = (_choiceDigit % 9) + 1;
                    Paths.Log("[PLAY] 听到未解锁提示，切换尝试选项 " + _choiceDigit);
                }
                if (t.IndexOf("已点击热点", StringComparison.Ordinal) >= 0) _hotspotsCompleted++;
                if (t.IndexOf("已点击第", StringComparison.Ordinal) >= 0) _inWorldCompleted++;
                if (t.IndexOf("画面上有", StringComparison.Ordinal) >= 0 &&
                    t.IndexOf("可以点击", StringComparison.Ordinal) >= 0)
                {
                    _lastInWorldSpeech = t;
                    Paths.Log("[PLAY] 听到世界物件播报：" + Trunc(t, 120));
                }
                if (t.IndexOf("已打开：", StringComparison.Ordinal) >= 0)
                {
                    _sceneCuesHeard++;
                    _uiCuePending = true;
                    Paths.Log("[PLAY] 听到界面提示：" + t);
                }
                if (t.IndexOf("正在播放制作人员名单", StringComparison.Ordinal) >= 0)
                {
                    _sceneCuesHeard++;
                    _reachedCredits = true;
                    Paths.Log("[PLAY] 听到制作人员名单播报！");
                }
                if (t.IndexOf("组：面板，", StringComparison.Ordinal) >= 0)
                {
                    _genericPanelCount++;
                }
                for (int m = 0; m < EnglishLeakMarkers.Length; m++)
                {
                    if (t.IndexOf(EnglishLeakMarkers[m], StringComparison.Ordinal) >= 0)
                    {
                        if (_englishLeaks.Count < 30) _englishLeaks.Add(EnglishLeakMarkers[m] + " in: " + Trunc(t, 80));
                    }
                }

                if (!IsSystemLine(t) && t.Length >= 2)
                {
                    _dialogueLines++;
                }
            }
        }

        private void TrackScript()
        {
            if (!Nano.Initialized) return;
            string sc = Mod.CurrentScriptPath();
            if (!string.IsNullOrEmpty(sc) && sc != _lastScript)
            {
                _lastScript = sc;
                _lastProgressAt = Now;
                if (_scriptsSet.Add(sc))
                {
                    _scriptsVisited.Add(sc);
                    Paths.Log("[PLAY] 剧本(" + _scriptsVisited.Count + "): " + sc +
                              " [台词=" + _dialogueLines + " 选项=" + _choicesCompleted +
                              " 热点=" + _hotspotsCompleted + " 世界=" + _inWorldCompleted +
                              " 导航=" + _uiActivations + "]");
                }
                if (sc.IndexOf("Ending", StringComparison.OrdinalIgnoreCase) >= 0) _reachedEnding = true;
                if (sc.IndexOf("Ending2", StringComparison.OrdinalIgnoreCase) >= 0) _reachedEnding2 = true;
                if (sc.IndexOf("Grand", StringComparison.OrdinalIgnoreCase) >= 0) _reachedGrand = true;
                if (_reachedEnding2 && sc.Equals("Title", StringComparison.OrdinalIgnoreCase))
                {
                    _returnedToTitleAfterEnding = true;
                    Paths.Log("[PLAY] Ending2 完成后已返回标题画面！");
                }
                if (sc.IndexOf("Igusa_GameOver", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _igusaWindowTry++;
                    Paths.Log("[PLAY] 触发 Igusa_GameOver，下次尝试第 " + (_igusaWindowTry + 1) + " 个窗口");
                }
            }
        }

        private void StepWaitEngine()
        {
            if (Nano.Initialized)
            {
                SetMode(Mode.WaitStartup);
                return;
            }
            if (Now - _t0 > 180f) Fail("等待引擎初始化超时");
        }

        private void StepWaitStartup()
        {
            if (_startupHintHeard && Now - _modeAt > 0.5f)
            {
                SetMode(Mode.TitleStart);
                return;
            }
            if (Now - _modeAt > 60f) Fail("等待启动播报超时");
        }

        private void StepTitleStart()
        {
            if (Now < _nextActionAt) return;
            if (!Mod.UiNavActive())
            {
                VInput.Request(KeyCode.LeftControl, KeyCode.LeftAlt, KeyCode.LeftShift, KeyCode.R);
                _nextActionAt = Now + 0.5f;
                return;
            }
            string cur = Mod.CurrentItemName();
            if (cur.IndexOf("NewGameButton", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                VInput.Request(KeyCode.Return);
                _uiActivations++;
                Paths.Log("[PLAY] 标题画面激活 NewGameButton（组=" + Mod.CurrentItemGroupRootName() + "）");
                SetMode(Mode.Play);
                _nextActionAt = Now + 1.0f;
                return;
            }
            VInput.Request(KeyCode.DownArrow);
            _nextActionAt = Now + 0.25f;
            if (Now - _modeAt > 25f) Fail("标题画面未找到 NewGameButton，当前=" + cur);
        }

        private void StepPlay()
        {
            // 1) 通关完成判定：
            //    · 到达 Grand 且播报制作人员名单，或
            //    · 完成 Ending2 并回到标题画面（单周目完整通关）
            if ((_reachedCredits && Now - _lastProgressAt > 3.0f) ||
                (_returnedToTitleAfterEnding && Now - _lastProgressAt > 2.0f))
            {
                Paths.Log("[PLAY] 完整通关达成！ending2=" + _reachedEnding2 + " grand=" + _reachedGrand + " credits=" + _reachedCredits);
                SetMode(Mode.Done);
                return;
            }

            // 2) 重读验证（前 5 句台词后按一次退格）
            if (!_repeatVerified && _dialogueLines >= 5 && !Mod.UiNavActive() &&
                Mod.ChoicesCount() == 0 && !Mod.HotspotsWaiting() && !Mod.InWorldHasEntries())
            {
                if (_repeatAt == 0f)
                {
                    _repeatAt = Now;
                    _repeatSpeechBase = _allSpeech.Count;
                    VInput.Request(KeyCode.Backspace);
                    Paths.Log("[PLAY] 按 Backspace 验证重读");
                    return;
                }
                if (Now - _repeatAt > 0.4f && _allSpeech.Count > _repeatSpeechBase)
                {
                    _repeatVerified = true;
                    Paths.Log("[PLAY] 重读验证通过");
                }
            }

            // 3) 若导航模式误开着，先关掉
            if (Mod.UiNavActive())
            {
                if (Now >= _nextActionAt)
                {
                    VInput.Request(KeyCode.LeftControl, KeyCode.LeftAlt, KeyCode.LeftShift, KeyCode.R);
                    _nextActionAt = Now + 0.4f;
                }
                return;
            }

            // 4) 选项：按数字键选择（若第 1 项未解锁则自动切到下一项）
            if (Mod.ChoicesCount() > 0)
            {
                if (Now - _lastDigitAt > 0.6f)
                {
                    int cnt = Mod.ChoicesCount();
                    int d = ((_choiceDigit - 1) % cnt) + 1;
                    VInput.Request((KeyCode)((int)KeyCode.Alpha0 + d));
                    _lastDigitAt = Now;
                    Paths.Log("[PLAY] 选项出现(" + cnt + ")：按 " + d);
                }
                return;
            }
            _choiceDigit = 1;

            // 5) @waitClick 场景热点：数字键 1 触发（Hotspots 已自动过滤 once 已点项）
            if (Mod.HotspotsWaiting())
            {
                if (Now - _lastDigitAt > 0.35f)
                {
                    VInput.Request(KeyCode.Alpha1);
                    _lastDigitAt = Now;
                    Paths.Log("[PLAY] 场景热点等待(" + Mod.HotspotsCount() + ")：按 1");
                }
                return;
            }

            // 6) 世界物件（WorldScriptTriggerButton 等）：数字键触发
            if (Mod.InWorldHasEntries())
            {
                if (Now - _lastDigitAt > 0.9f)
                {
                    int cnt = Mod.InWorldCount();
                    int d = 1;
                    if (_lastScript.IndexOf("Igusa4", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        // Igusa4 有 5 扇眼窗（右侧窗口对应正确路线），等出现播报后再按语音编号点右侧窗口
                        int rightIdx = FindSpeechOptionIndex(_lastInWorldSpeech, "右侧窗口");
                        if (rightIdx > 0 && rightIdx <= cnt) d = rightIdx;
                        else if (cnt < 5 && Now - _lastProgressAt < 3.0f) return;
                        else d = (_igusaWindowTry % cnt) + 1;
                    }
                    else if (_inworldRetryDigit > 1 && _inworldRetryDigit <= cnt)
                    {
                        d = _inworldRetryDigit;
                    }
                    VInput.Request((KeyCode)((int)KeyCode.Alpha0 + d));
                    _lastDigitAt = Now;
                    Paths.Log("[PLAY] 世界物件(" + cnt + ")：按 " + d);
                    _inworldRetryDigit = (d % cnt) + 1;
                }
                return;
            }
            _inworldRetryDigit = 1;

            // 7) 收到交互 UI 提示，或者剧情停滞 > 2.2s 且未在播放 → 进入导航模式操作 UI
            bool idle = (Now - _lastProgressAt > 2.2f) && !Mod.IsScriptPlaying();
            bool longIdle = (Now - _lastProgressAt > 6.5f);
            if (_uiCuePending && Now - _lastProgressAt > 0.8f || idle || longIdle)
            {
                _uiCuePending = false;
                _navEntered = false;
                _navSteps = 0;
                _navGroupHops = 0;
                _navInputFilled = false;
                _lastNavItem = "";
                _sameNavItem = 0;
                SetMode(Mode.NavAct);
                return;
            }

            // 8) 正常推进剧情台词（测试驱动加速推进与等待，仍逐句走完整朗读与所有交互）
            if (Time.timeScale < 3.5f) Time.timeScale = 4f;
            if (Now - _lastContinueAt > 0.03f)
            {
                if (Nano.Continue()) _continueClicks++;
                _lastContinueAt = Now;
            }
        }

        private void StepNavAct()
        {
            if (Time.timeScale != 1f) Time.timeScale = 1f;
            if (Now < _nextActionAt) return;

            // 若在导航期间突然出现选项/热点/世界物件，退出导航回到 Play
            if (Mod.ChoicesCount() > 0 || Mod.HotspotsWaiting())
            {
                if (Mod.UiNavActive())
                    VInput.Request(KeyCode.LeftControl, KeyCode.LeftAlt, KeyCode.LeftShift, KeyCode.R);
                SetMode(Mode.Play);
                return;
            }

            if (!Mod.UiNavActive())
            {
                if (!_navEntered)
                {
                    _navEntered = true;
                    VInput.Request(KeyCode.LeftControl, KeyCode.LeftAlt, KeyCode.LeftShift, KeyCode.R);
                    _nextActionAt = Now + 0.45f;
                    return;
                }
                // 已经退出了导航（例如按回车激活按钮后 UI 消失），回到 Play
                SetMode(Mode.Play);
                return;
            }

            string groupRoot = Mod.CurrentItemGroupRootName();
            string cur = Mod.CurrentItemName();
            int groupItems = Mod.CurrentGroupItemCount();
            int groupCount = Mod.GroupCount();

            if (cur == _lastNavItem) _sameNavItem++;
            else { _lastNavItem = cur; _sameNavItem = 0; }

            // 跳过对话框控制栏组与标题画面隐藏彩蛋 Object1（防误入 SecretSister1 循环）
            bool isControlBar = groupRoot.IndexOf("Printer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                groupRoot.IndexOf("Dialogue", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                groupRoot.IndexOf("ControlPanel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                (groupRoot.IndexOf("TitleUI", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                 cur.Equals("Object1", StringComparison.OrdinalIgnoreCase)) ||
                                ControlBarButtons.Contains(cur);

            if (isControlBar && groupCount > 1 && _navGroupHops < groupCount)
            {
                VInput.Request(KeyCode.PageDown);
                _navGroupHops++;
                _navSteps = 0;
                _sameNavItem = 0;
                _nextActionAt = Now + 0.3f;
                return;
            }

            // 若当前项是输入框（HiyakawaInputUI 读心输入框）：激活、填字、跳去点确定
            if (Mod.CurrentItemIsInputField() && !_navInputFilled)
            {
                Mod.SetCurrentInputText("sister");
                _navInputFilled = true;
                Paths.Log("[PLAY] 在输入框填写文本：" + cur);
                VInput.Request(KeyCode.DownArrow);
                _nextActionAt = Now + 0.3f;
                return;
            }

            // 结局结束后回到标题画面：直接收尾判定通关（不再重开第二周目）
            if (_reachedEnding2 && groupRoot.IndexOf("TitleUI", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _returnedToTitleAfterEnding = true;
                Paths.Log("[PLAY] Ending2 结束并回到 TitleUI，单周目完整通关达成！");
                SetMode(Mode.Done);
                return;
            }

            // 在非控制栏组里，按轮询游标选一个未点过的交互控件
            if (!isControlBar && !string.IsNullOrEmpty(cur))
            {
                int cursor;
                _uiClickCursor.TryGetValue(groupRoot, out cursor);
                if (groupItems > 0) cursor = cursor % groupItems;

                if (_navSteps < cursor && _sameNavItem < 2)
                {
                    VInput.Request(KeyCode.DownArrow);
                    _navSteps++;
                    _nextActionAt = Now + 0.2f;
                    return;
                }

                // 激活当前交互项！
                _uiClickCursor[groupRoot] = cursor + 1;
                VInput.Request(KeyCode.Return);
                _uiActivations++;
                Paths.Log("[PLAY] 导航激活：" + cur + "（组=" + groupRoot + "，第 " + (cursor + 1) + "/" + groupItems + " 项）");
                _lastProgressAt = Now;
                _nextActionAt = Now + 0.8f;
                SetMode(Mode.Play);
                return;
            }

            // 兜底：退出导航回去继续推剧情
            VInput.Request(KeyCode.LeftControl, KeyCode.LeftAlt, KeyCode.LeftShift, KeyCode.R);
            _nextActionAt = Now + 0.4f;
            SetMode(Mode.Play);
        }

        private void StepDone()
        {
            Time.timeScale = 1f;
            if (_resultWritten) return;
            WriteResult();
            _resultWritten = true;
            Paths.Log("[PLAY] 通关报告已写入，退出游戏");
            Application.Quit();
        }

        public void WriteFinal()
        {
            if (_resultWritten) return;
            WriteResult();
            _resultWritten = true;
        }

        private void SetMode(Mode m)
        {
            _mode = m;
            _modeAt = Now;
            _nextActionAt = Now;
        }

        private void Fail(string why)
        {
            if (_done) return;
            _error = why;
            Paths.Log("[PLAY] 失败：" + why);
            WriteResult();
            _done = true;
            Application.Quit();
        }

        private static bool IsSystemLine(string t)
        {
            string[] markers = {
                "无障碍补丁已加载", "导航模式", "已退出导航", "当前界面", "出现 ", "选项：",
                "已选择", "等待场景", "已点击", "画面上有", "语音后端", "这是退出游戏", "已激活",
                "该项当前", "只有一个面板组", "已进入", "按数字键", "还没有可以重读", "已打开：",
                "正在播放制作人员名单", " / ",
            };
            for (int i = 0; i < markers.Length; i++)
                if (t.IndexOf(markers[i], StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        private static int FindSpeechOptionIndex(string speech, string keyword)
        {
            if (string.IsNullOrEmpty(speech) || string.IsNullOrEmpty(keyword)) return 0;
            for (int n = 1; n <= 9; n++)
            {
                string pat = n + " " + keyword;
                if (speech.IndexOf(pat, StringComparison.Ordinal) >= 0) return n;
            }
            return 0;
        }

        private static string Trunc(string s, int n)
        {
            return s.Length <= n ? s : s.Substring(0, n) + "...";
        }

        private static string JsonStr(string s)
        {
            if (s == null) return "null";
            return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r") + "\"";
        }

        private void WriteResult()
        {
            try
            {
                bool ok = _error == null && _startupHintHeard && _dialogueLines >= 100 &&
                          (_reachedCredits || _returnedToTitleAfterEnding);
                var sb = new StringBuilder();
                sb.Append("{\n");
                sb.Append("  \"ok\": ").Append(ok ? "true" : "false").Append(",\n");
                sb.Append("  \"scenario\": \"playthrough\",\n");
                sb.Append("  \"error\": ").Append(JsonStr(_error)).Append(",\n");
                sb.Append("  \"elapsedSeconds\": ").Append((Now - _t0).ToString("0.0")).Append(",\n");
                sb.Append("  \"dialogueLines\": ").Append(_dialogueLines).Append(",\n");
                sb.Append("  \"choicesCompleted\": ").Append(_choicesCompleted).Append(",\n");
                sb.Append("  \"hotspotsCompleted\": ").Append(_hotspotsCompleted).Append(",\n");
                sb.Append("  \"inWorldCompleted\": ").Append(_inWorldCompleted).Append(",\n");
                sb.Append("  \"uiActivations\": ").Append(_uiActivations).Append(",\n");
                sb.Append("  \"sceneCuesHeard\": ").Append(_sceneCuesHeard).Append(",\n");
                sb.Append("  \"continueClicks\": ").Append(_continueClicks).Append(",\n");
                sb.Append("  \"genericPanelCount\": ").Append(_genericPanelCount).Append(",\n");
                sb.Append("  \"englishLeakCount\": ").Append(_englishLeaks.Count).Append(",\n");
                sb.Append("  \"scriptsVisitedCount\": ").Append(_scriptsVisited.Count).Append(",\n");
                sb.Append("  \"lastScript\": ").Append(JsonStr(_lastScript)).Append(",\n");
                sb.Append("  \"milestones\": {\n");
                sb.Append("    \"startup_hint\": ").Append(_startupHintHeard ? "true" : "false").Append(",\n");
                sb.Append("    \"repeat\": ").Append(_repeatVerified ? "true" : "false").Append(",\n");
                sb.Append("    \"choices\": ").Append(_choicesCompleted > 0 ? "true" : "false").Append(",\n");
                sb.Append("    \"hotspots\": ").Append(_hotspotsCompleted > 0 ? "true" : "false").Append(",\n");
                sb.Append("    \"inworld\": ").Append(_inWorldCompleted > 0 ? "true" : "false").Append(",\n");
                sb.Append("    \"scene_cues\": ").Append(_sceneCuesHeard > 0 ? "true" : "false").Append(",\n");
                sb.Append("    \"ending\": ").Append(_reachedEnding ? "true" : "false").Append(",\n");
                sb.Append("    \"grand\": ").Append(_reachedGrand ? "true" : "false").Append(",\n");
                sb.Append("    \"credits\": ").Append(_reachedCredits ? "true" : "false").Append("\n");
                sb.Append("  },\n");
                sb.Append("  \"scriptsVisited\": [");
                for (int i = 0; i < _scriptsVisited.Count; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(JsonStr(_scriptsVisited[i]));
                }
                sb.Append("],\n");
                sb.Append("  \"englishLeaks\": [");
                for (int i = 0; i < _englishLeaks.Count; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(JsonStr(_englishLeaks[i]));
                }
                sb.Append("]\n");
                sb.Append("}\n");
                File.WriteAllText(Paths.ResultJson, sb.ToString(), Enc.Utf8);
            }
            catch (Exception e) { Paths.WriteCrash("write-result", e.ToString()); }
        }
    }
}
