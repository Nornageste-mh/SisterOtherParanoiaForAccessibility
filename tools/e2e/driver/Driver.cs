using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace SopA11yE2E
{
    /// <summary>
    /// 零系统输入的 E2E 状态机。
    ///
    /// 由 E2ePlugin 在「模组 Plugin.Update 的 prefix」里逐帧 Tick()，所以本帧
    /// 伪造的按键一定在模组读输入之前就位。所有推进都只碰进程内对象：
    ///   · 按键 = VInput（Harmony 替换 UnityEngine.Input 读取）
    ///   · 剧情推进 = Naninovel IInputSampler("Continue").Activate()
    ///   · 播报断言 = 读语音桩写出的日志
    /// 没有 SetForegroundWindow / SendInput / keybd_event / PostMessage。
    /// </summary>
    internal sealed class Driver
    {
        private enum Phase
        {
            WaitEngine,
            Startup,
            NavEnter,
            NavScan,
            QuitArm,
            QuitCancel,
            NavFindStart,
            Story,
            ChoiceProbe,
            SingleChoiceProbe,
            HotspotProbe,
            Done,
        }

        private Phase _phase = Phase.WaitEngine;
        private float _t0 = -1f;
        private float _phaseAt;
        private float _nextActionAt;
        private bool _done;
        private bool _resultWritten;
        private string _error;

        private readonly List<SpeechRecord> _new = new List<SpeechRecord>();
        private readonly List<string> _all = new List<string>();
        private readonly Dictionary<string, bool> _ms = new Dictionary<string, bool>();
        private readonly List<string> _itemsSeen = new List<string>();
        private readonly StringBuilder _timeline = new StringBuilder();

        private string _lastItem = "";
        private int _sameItem;
        private int _groupHops;
        private int _scanSteps;
        private bool _navToggleSent;
        private bool _quitArmSent;
        private bool _quitCancelSentA;
        private bool _quitCancelSentReturn;
        private int _quitPromptCount;
        private int _quitPromptCountBeforeCancel;
        private bool _startSent;
        private bool _navOffTried;

        private int _lineCount;
        private string _lastLine = "";
        private int _choicesSeen;
        private bool _choiceSelected;
        private bool _choiceDigitSent;
        private float _choiceAt;
        private bool _repeatTried;
        private int _inworldDigit = 1;
        private float _lastSpeechAt;
        private float _probeAt;
        private float _probeDigitAt;
        private bool _probeDigitSent;
        private int _probeRetry;
        private int _singleRetry;
        private int _probeSpeechAt;
        private float _hotspotAt;
        private float _hotspotDigitAt;
        private float _singleAt;
        private float _singleDigitAt;
        private bool _singleDigitSent;
        private int _singleSpeechAt;
        private int _stallStep;
        private float _stallAt;
        private int _repeatCheckAt;
        private float _repeatAt;
        private float _lastContinueAt;
        private int _continueCount;

        private float Now { get { return Time.realtimeSinceStartup; } }
        private float TimeLimit { get { return Env.F("SOP_E2E_TIME_LIMIT", 900f); } }
        private float StorySeconds { get { return Env.F("SOP_E2E_STORY_SECONDS", 420f); } }
        private string QuitName { get { return Env.S("SOP_E2E_QUIT_NAME", "Exit"); } }
        private string StartName { get { return Env.S("SOP_E2E_START_NAME", "Start"); } }
        private bool TestF9 { get { return Env.S("SOP_E2E_TEST_F9", "0") == "1"; } }

        // ==================== 每帧入口 ====================

        public void Tick()
        {
            if (_done) return;
            try
            {
                if (_t0 < 0f)
                {
                    _t0 = Now;
                    _phaseAt = _t0;
                    _nextActionAt = _t0;
                    Paths.Log("[E2E] driver 开始：零系统输入模式；结果目录 " + Paths.OutDir);
                }

                // 1) 抬起上一帧的「按键」，让下一帧的 GetKey 变成 false
                VInput.Release();
                // 2) 收语音
                Pump();
                // 3) 处理播报里的事件（可能顺带请求一次数字键）
                ProcessSpeech();

                if (Now - _t0 > TimeLimit) { Fail("总超时 " + TimeLimit.ToString("0") + " 秒"); return; }

                switch (_phase)
                {
                    case Phase.WaitEngine: StepWaitEngine(); break;
                    case Phase.Startup: StepStartup(); break;
                    case Phase.NavEnter: StepNavEnter(); break;
                    case Phase.NavScan: StepNavScan(); break;
                    case Phase.QuitArm: StepQuitArm(); break;
                    case Phase.QuitCancel: StepQuitCancel(); break;
                    case Phase.NavFindStart: StepNavFindStart(); break;
                    case Phase.Story: StepStory(); break;
                    case Phase.ChoiceProbe: StepChoiceProbe(); break;
                    case Phase.SingleChoiceProbe: StepSingleChoiceProbe(); break;
                    case Phase.HotspotProbe: StepHotspotProbe(); break;
                    case Phase.Done: StepDone(); break;
                }
            }
            catch (Exception e)
            {
                Fail("Tick 异常：" + e);
            }
        }

        private void Pump()
        {
            var recs = SpeechLog.ReadNew();
            if (recs.Count == 0) return;
            _new.AddRange(recs);
            for (int i = 0; i < recs.Count; i++)
            {
                string t = recs[i].Text;
                if (string.IsNullOrEmpty(t)) continue;
                _all.Add(t);
            }
        }

        private static readonly string[] SystemMarkers =
        {
            "无障碍补丁已加载", "导航模式", "已退出导航", "当前界面", "出现 ", "选项：",
            "已选择", "等待场景", "已点击", "画面上有", "语音后端", "这是退出游戏", "已激活",
            "该项当前", "只有一组", "已进入", "按数字键", "还没有可以重读", "第 ", " / ",
            "快捷键", "提示：", "已跳过",
        };

        private static bool IsSystemLine(string t)
        {
            for (int i = 0; i < SystemMarkers.Length; i++)
                if (t.IndexOf(SystemMarkers[i], StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        private void ProcessSpeech()
        {
            if (_new.Count == 0) return;
            _lastSpeechAt = Now;
            for (int i = 0; i < _new.Count; i++)
            {
                string t = _new[i].Text;
                if (t == null) continue;

                if (t.IndexOf("无障碍补丁已加载", StringComparison.Ordinal) >= 0) Mark("startup_hint");
                if (t.IndexOf("这是退出游戏", StringComparison.Ordinal) >= 0) _quitPromptCount++;

                if (t.IndexOf("出现 ", StringComparison.Ordinal) >= 0 &&
                    t.IndexOf("个选项", StringComparison.Ordinal) >= 0)
                {
                    _choicesSeen++;
                    if (!_choiceDigitSent)
                    {
                        _choiceDigitSent = true;
                        _choiceAt = Now + 0.35f;
                        _nextActionAt = _choiceAt;
                        Paths.Log("[E2E] 听到选项播报（第 " + _choicesSeen + " 次），准备按数字键");
                    }
                }

                if (t.IndexOf("等待场景点击", StringComparison.Ordinal) >= 0)
                {
                    Mark("hotspot_prompt");
                    if (_phase == Phase.Story) { VInput.Request(KeyCode.Alpha1); Paths.Log("[E2E] 场景热点：按 1"); }
                }

                if (t.IndexOf("画面上有", StringComparison.Ordinal) >= 0 &&
                    t.IndexOf("可以点击", StringComparison.Ordinal) >= 0)
                {
                    Mark("inworld_prompt");
                    if (_phase == Phase.Story) { VInput.Request(KeyCode.Alpha1); Paths.Log("[E2E] 世界物件：按 1"); }
                }

                if (t.IndexOf("已点击热点", StringComparison.Ordinal) >= 0) Mark("hotspot");
                if (t.IndexOf("已点击第", StringComparison.Ordinal) >= 0) Mark("inworld_click");
                if (t.IndexOf("已选择", StringComparison.Ordinal) >= 0) { _choiceSelected = true; Mark("choice"); }
                if (t.IndexOf("未解锁", StringComparison.Ordinal) >= 0 && _choicesSeen > 0)
                {
                    // 第 1 项未解锁：改按 2
                    VInput.Request(KeyCode.Alpha2);
                    Paths.Log("[E2E] 第 1 项未解锁，改按 2");
                }

                if (!IsSystemLine(t) && t.Length >= 2)
                {
                    _lineCount++;
                    _lastLine = t;
                    if (_lineCount == 1) Mark("first_line");
                }
            }
            _new.Clear();
        }

        // ==================== 阶段实现 ====================

        private void StepWaitEngine()
        {
            if (Nano.Initialized)
            {
                Paths.Log("[E2E] Naninovel 引擎已初始化");
                Mark("engine_ready");
                SetPhase(Phase.Startup);
                return;
            }
            if (Now - _t0 > 240f) Fail("等待 Naninovel 引擎初始化超时（240 秒）");
        }

        private void StepStartup()
        {
            if (Ms("startup_hint") && !_navToggleSent && Now - _phaseAt > 1.0f)
            {
                if (TestF9)
                {
                    VInput.Request(KeyCode.F9);
                    Paths.Log("[E2E] 按 F9 切后端");
                    _navToggleSent = true; // 借用一下，避免重复按
                }
                if (!TestF9) { SetPhase(Phase.NavEnter); return; }
            }

            if (TestF9 && _navToggleSent && Now - _phaseAt > 5.0f)
            {
                if (SpeechContains("语音后端")) Mark("backend_f9");
                SetPhase(Phase.NavEnter);
                return;
            }

            if (!TestF9 && Now - _phaseAt > 120f)
                Fail("等待启动提示超时（模组 6 秒后应播报「无障碍补丁已加载」）");
        }

        private void StepNavEnter()
        {
            if (Now - _phaseAt > 0.5f && !_navToggleSent)
            {
                VInput.Request(KeyCode.LeftControl, KeyCode.LeftAlt, KeyCode.LeftShift, KeyCode.R);
                _navToggleSent = true;
                _nextActionAt = Now + 0.6f;
                Paths.Log("[E2E] 合成导航开关键");
                return;
            }

            if (Mod.UiNavActive() || SpeechContains("导航模式"))
            {
                Mark("nav_enter");
                SetPhase(Phase.NavScan);
                return;
            }

            if (Now - _phaseAt > 6f)
            {
                // 重试一次（可能上一帧组合键与游戏输入相撞）
                if (_scanSteps < 2)
                {
                    _scanSteps++;
                    _navToggleSent = false;
                    _phaseAt = Now;
                    Paths.Log("[E2E] 导航模式未出现，重试组合键");
                    return;
                }
                Fail("合成导航开关键后没有进入导航模式");
            }
        }

        private void StepNavScan()
        {
            if (Now - _phaseAt < 0.9f) return;

            string cur = Mod.CurrentItemName();
            if (cur != _lastItem)
            {
                if (_lastItem.Length > 0) Paths.Log("[E2E] 导航项：" + _lastItem + " → " + cur +
                    "（" + Mod.CurrentItemLabel() + "）");
                _lastItem = cur;
                if (cur.Length > 0 && !_itemsSeen.Contains(cur)) _itemsSeen.Add(cur);
                _sameItem = 0;
            }
            else _sameItem++;

            if (_itemsSeen.Count >= 2) Mark("nav_items");

            if (cur.Length > 0 && NameMatches(cur, QuitName))
            {
                _quitPromptCount = 0;
                SetPhase(Phase.QuitArm);
                Paths.Log("[E2E] 找到退出项：" + cur);
                return;
            }

            if (Now < _nextActionAt) return;
            if (Now - _all.Count * 0f > 0f) { /* keep analyzer quiet */ }

            if (_sameItem >= 4 && _groupHops < 4)
            {
                VInput.Request(KeyCode.PageDown);
                _groupHops++;
                Paths.Log("[E2E] 导航项走到底，PageDown 换组（第 " + _groupHops + " 次）");
            }
            else if (_scanSteps < 45)
            {
                VInput.Request(KeyCode.DownArrow);
                _scanSteps++;
            }
            else
            {
                Fail("导航列表里没找到「" + QuitName + "」；已见项：" + string.Join(" / ", _itemsSeen));
                return;
            }
            _nextActionAt = Now + 0.45f;
        }

        private void StepQuitArm()
        {
            if (!_quitArmSent && Now - _phaseAt > 0.2f)
            {
                _quitArmSent = true;
                _quitPromptCount = 0;
                VInput.Request(KeyCode.Return);
                _nextActionAt = Now + 0.8f;
                Paths.Log("[E2E] 配置快照 " + Mod.QuitConfigInfo() + "；当前项=" + Mod.CurrentItemName());
                Paths.Log("[E2E] 回车激活退出项");
                return;
            }
            if (_quitArmSent && _quitPromptCount > 0)
            {
                Mark("quit_confirm");
                _quitPromptCountBeforeCancel = _quitPromptCount;
                SetPhase(Phase.QuitCancel);
                return;
            }
            if (_quitArmSent && Now - _phaseAt > 8f)
                Fail("按回车后没有听到「这是退出游戏」确认提示");
        }

        private void StepQuitCancel()
        {
            if (!_quitCancelSentA && Now - _phaseAt > 0.2f)
            {
                _quitCancelSentA = true;
                VInput.Request(KeyCode.A);
                Paths.Log("[E2E] 按 A（任意非确认键）");
                _nextActionAt = Now + 0.5f;
                return;
            }
            if (_quitCancelSentA && !_quitCancelSentReturn && Now >= _nextActionAt)
            {
                _quitCancelSentReturn = true;
                VInput.Request(KeyCode.Return);
                _nextActionAt = Now + 1.6f;
                Paths.Log("[E2E] 再按回车：若已取消，应重新播报确认提示");
                return;
            }
            if (_quitCancelSentReturn && _quitPromptCount > _quitPromptCountBeforeCancel)
            {
                Mark("quit_cancel_ok");
                Mark("quit_cancel"); // 兼容旧汇总名
                SetPhase(Phase.NavFindStart);
                return;
            }
            if (_quitCancelSentReturn && Now >= _nextActionAt)
                Fail("按 A 后确认没有被取消（再按回车没有重新播报确认提示）");
        }

        private void StepNavFindStart()
        {
            if (!_quitCancelSentA || Now - _phaseAt < 0.2f)
            {
                if (Now - _phaseAt < 1.6f) return;
            }

            if (!_startSent)
            {
                string cur = Mod.CurrentItemName();
                if (cur.Length > 0 && NameMatches(cur, StartName))
                {
                    VInput.Request(KeyCode.Return);
                    _startSent = true;
                    SetPhase(Phase.Story);
                    Mark("start_game");
                    _lastContinueAt = Now;
                    Paths.Log("[E2E] 回车激活开始项：" + cur);
                    return;
                }

                if (Now >= _nextActionAt)
                {
                    if (Mod.CurrentItemName() == "" && Now - _phaseAt > 5f)
                    {
                        Fail("退出确认取消后导航界面为空");
                        return;
                    }
                    VInput.Request(KeyCode.DownArrow);
                    _nextActionAt = Now + 0.45f;
                    _scanSteps++;
                    if (_scanSteps > 30) Fail("导航里没找到开始项「" + StartName + "」");
                }
            }
        }

        private void StepStory()
        {
            if (!_navOffTried && Mod.UiNavActive() && Now - _phaseAt > 2.5f)
            {
                _navOffTried = true;
                VInput.Request(KeyCode.LeftControl, KeyCode.LeftAlt, KeyCode.LeftShift, KeyCode.R);
                Paths.Log("[E2E] 导航模式还开着，补按组合键退出");
                return;
            }

            // 数字键选择选项（延迟一拍，等选项面板真正可交互）
            if (_choiceDigitSent && !_choiceSelected && Now >= _choiceAt)
            {
                VInput.Request(KeyCode.Alpha1);
                _choiceDigitSent = false;
                Paths.Log("[E2E] 按 1 选择第 1 个选项");
            }

            // 重读测试：至少 3 句之后按一次退格
            if (!_repeatTried && _lineCount >= 3 && !_choiceDigitSent)
            {
                _repeatTried = true;
                _repeatAt = Now;
                _repeatCheckAt = _all.Count;
                VInput.Request(KeyCode.Backspace);
                Paths.Log("[E2E] 按退格重读（当前台词数 " + _lineCount + "）");
                return;
            }
            if (_repeatTried && !Ms("repeat") && Now - _repeatAt > 0.2f && Now - _repeatAt < 2.5f)
            {
                if (_all.Count > _repeatCheckAt) Mark("repeat"); // 有新的播报 = 重读生效
            }

            // 场景里有可点击的世界物件时，轮流按 1..n（每个物件都要试，避免卡在某个必须点击的画面上）
            if (Mod.InWorldCount() > 0 && Now - _lastContinueAt > 0.6f)
            {
                int n = Mod.InWorldCount();
                if (n > 3) n = 3;
                if (_inworldDigit > n) _inworldDigit = 1;
                VInput.Request((KeyCode)System.Enum.Parse(typeof(KeyCode), "Alpha" + _inworldDigit));
                Paths.Log("[E2E] 世界物件：按 " + _inworldDigit + "（共 " + n + " 项）");
                _inworldDigit++;
                if (_inworldDigit > n) _inworldDigit = 1;
                _lastContinueAt = Now;
                return;
            }

            // 卡住救援：8 秒没有新播报，就在导航里按一次回车，试着激活当前项（例如关卡选择）
            if (Now - _lastSpeechAt > 8f && !_choiceDigitSent)
            {
                if (_stallStep == 0)
                {
                    _stallStep = 1;
                    _stallAt = Now;
                    VInput.Request(KeyCode.LeftControl, KeyCode.LeftAlt, KeyCode.LeftShift, KeyCode.R);
                    Paths.Log("[E2E] 8 秒无新播报，尝试打开导航找可激活项");
                    return;
                }
                if (_stallStep == 1 && Now - _stallAt > 1.5f)
                {
                    _stallStep = 2;
                    _stallAt = Now;
                    Paths.Log("[E2E] 导航当前项：" + Mod.CurrentItemName());
                    VInput.Request(KeyCode.Return);
                    return;
                }
                if (_stallStep == 2 && Now - _stallAt > 2.5f)
                {
                    _stallStep = 3;
                    _stallAt = Now;
                    if (Mod.UiNavActive()) VInput.Request(KeyCode.LeftControl, KeyCode.LeftAlt, KeyCode.LeftShift, KeyCode.R);
                    Paths.Log("[E2E] 收尾：关闭导航，继续推进");
                    return;
                }
                if (_stallStep == 3 && Now - _stallAt > 1.2f)
                {
                    _stallStep = 0;
                    _lastSpeechAt = Now;
                    return;
                }
                if (_stallStep > 0) return;
            }
            // 推进剧情：0.6 秒点一次「继续」
            if (Now - _lastContinueAt > 0.6f && !(_choiceDigitSent))
            {
                if (Nano.Continue()) _continueCount++;
                _lastContinueAt = Now;
            }

            if (_lineCount >= 5) Mark("story_lines");

            bool enough = _choiceSelected && _lineCount >= 8;
            if (enough)
            {
                Paths.Log("[E2E] 剧情阶段达成：台词 " + _lineCount + " 句，选项 " + _choicesSeen +
                          " 次，选择成功=" + _choiceSelected);
                SetPhase(Phase.Done);
                return;
            }

            if (Now - _phaseAt > StorySeconds)
            {
                Paths.Log("[E2E] 剧情阶段超时（" + StorySeconds.ToString("0") + " 秒），转入选项探针");
                SetPhase(Phase.ChoiceProbe);
            }
        }

        /// <summary>
        /// 探针按数字键前必须确认导航模式是关的：Plugin.HandleDigitKeys() 在 UiNav.Active 时
        /// 会直接跳过数字键，之前剧情阶段的卡住救援可能把导航打开后没有关掉。
        /// 返回 true 表示可以按数字键；false 表示刚发出关闭组合键，需要等下一帧。
        /// </summary>
        private bool EnsureNavOff(string who)
        {
            if (!Mod.UiNavActive()) return true;
            Mod.UiNavToggle();
            Paths.Log("[E2E] " + who + "：导航模式仍开着，先按组合键关闭");
            return false;
        }

        /// <summary>
        /// 选项探针（对照真实脚本结构）：本作的 @choice 是 Naninovel 的分支命令，
        /// 每个选项下面缩进的是「选中后播放的段落」，整组后面跟 @stop。
        /// 这里按 Main/Dokudami/Dokudami3 的真实写法注入两个选项：
        ///   @choice "…"
        ///       @wait 0.2
        ///   @choice "…"
        ///       @wait 0.2
        ///   @stop
        /// 验证 Choices 的「出现 2 个选项」播报与数字键选择。
        /// </summary>
        private void StepChoiceProbe()
        {
            if (_probeAt == 0f)
            {
                _probeAt = Now;
                _probeSpeechAt = _all.Count;
                const string text =
                    "@choice \"根っからの悪人に思えない。\\n今なら心を改めてどうにか生きていける。\"\n" +
                    "    @wait 0.2\n" +
                    "@choice \"あんなバカヤンキー、因果応報か。\"\n" +
                    "    @wait 0.2\n" +
                    "@stop\n";
                bool ok = Mod.PlayTransient("e2e_choice", text);
                Paths.Log("[E2E] 选项探针：注入临时脚本（真实两选项结构） " + (ok ? "成功" : "失败"));
                return;
            }

            if (!_probeDigitSent && Mod.ChoicesCount() > 0 && Now - _probeAt > 1.5f)
            {
                if (!EnsureNavOff("选项探针")) return;
                _probeDigitSent = true;
                _probeDigitAt = Now;
                Mark("choice");
                Paths.Log("[E2E] 选项探针：看到 " + Mod.ChoicesCount() + " 个选项，面板 " +
                          Mod.ChoiceHandlerInfo() + "，按 2 选择第二项");
                VInput.Request(KeyCode.Alpha2);
                return;
            }

            if (!_probeDigitSent && Now - _probeAt > 10f)
            {
                Paths.Log("[E2E] 选项探针：10 秒内没有选项出现，跳过");
                SetPhase(Phase.SingleChoiceProbe);
                return;
            }

            if (_probeDigitSent && Now - _probeDigitAt > 1.2f)
            {
                bool selected = false;
                for (int i = _probeSpeechAt; i < _all.Count; i++)
                {
                    if (_all[i] != null && _all[i].Contains("已选择")) { selected = true; break; }
                }
                if (!selected && _probeRetry < 2)
                {
                    if (!EnsureNavOff("选项探针重试")) return;
                    _probeRetry++;
                    _probeDigitAt = Now;
                    VInput.Request(KeyCode.Alpha2);
                    Paths.Log("[E2E] 选项探针：没听到「已选择」，重按 2（第 " + _probeRetry + " 次）");
                    return;
                }
                if (selected) Mark("choice_click");
                Paths.Log("[E2E] 选项探针结束：选择播报=" + selected);
                SetPhase(Phase.SingleChoiceProbe);
            }
        }

        /// <summary>
        /// 单选探针（本作最常见的「诡异选项」）：脚本里只有一个 @choice，
        /// 选中前剧情停住，玩家必须选中它才能继续（Main/Dokudami/Dokudami4 的写法）。
        /// 验证模组能播报「出现 1 个选项」并用数字键 1 选中。
        /// </summary>
        private void StepSingleChoiceProbe()
        {
            if (_singleAt == 0f)
            {
                _singleAt = Now;
                _singleSpeechAt = _all.Count;
                const string text =
                    "@choice \"こんな人、知りません。\"\n" +
                    "    @wait 0.2\n" +
                    "@stop\n";
                bool ok = Mod.PlayTransient("e2e_single_choice", text);
                Paths.Log("[E2E] 单选探针：注入临时脚本（真实单选结构） " + (ok ? "成功" : "失败"));
                return;
            }

            if (!_singleDigitSent && Mod.ChoicesCount() > 0 && Now - _singleAt > 1.5f)
            {
                if (!EnsureNavOff("单选探针")) return;
                _singleDigitSent = true;
                _singleDigitAt = Now;
                Mark("single_choice");
                Paths.Log("[E2E] 单选探针：看到 " + Mod.ChoicesCount() + " 个选项，按 1 选中");
                VInput.Request(KeyCode.Alpha1);
                return;
            }

            if (!_singleDigitSent && Now - _singleAt > 10f)
            {
                Paths.Log("[E2E] 单选探针：10 秒内没有选项出现，跳过");
                SetPhase(Phase.HotspotProbe);
                return;
            }

            if (_singleDigitSent && Now - _singleDigitAt > 1.2f)
            {
                bool selected = false;
                for (int i = _singleSpeechAt; i < _all.Count; i++)
                {
                    if (_all[i] != null && _all[i].Contains("已选择")) { selected = true; break; }
                }
                if (!selected && _singleRetry < 2)
                {
                    if (!EnsureNavOff("单选探针重试")) return;
                    _singleRetry++;
                    _singleDigitAt = Now;
                    VInput.Request(KeyCode.Alpha1);
                    Paths.Log("[E2E] 单选探针：没听到「已选择」，重按 1（第 " + _singleRetry + " 次）");
                    return;
                }
                if (selected) Mark("single_choice_click");
                Paths.Log("[E2E] 单选探针结束：选择播报=" + selected);
                SetPhase(Phase.HotspotProbe);
            }
        }
        /// <summary>
        /// 热点探针：注入一段 @waitClick 临时脚本，验证 Hotspots 的「等待场景点击」播报。
        /// </summary>
        private void StepHotspotProbe()
        {
            if (_hotspotAt == 0f)
            {
                _hotspotAt = Now;
                // WaitClick.TargetIds 是 [RequiredParameter] 且别名 id（Cecil 实查），
                // 不给 id 命令会解析失败、钩子根本不触发，所以这里给一个探测用的假 id。
                bool ok = Mod.HotspotHook("e2e_probe");
                Paths.Log("[E2E] 热点探针：直接调用 Hotspots.OnCommandExecutionStart(假 id) " + (ok ? "成功" : "失败"));
                return;
            }

            if (_hotspotDigitAt == 0f)
            {
                for (int i = 0; i < _all.Count; i++)
                {
                    if (_all[i] != null && _all[i].Contains("等待场景点击")) { Mark("hotspot_prompt"); break; }
                }
                if (Ms("hotspot_prompt"))
                {
                    if (!EnsureNavOff("热点探针")) return;
                    _hotspotDigitAt = Now;
                    VInput.Request(UnityEngine.KeyCode.Alpha1);
                    Paths.Log("[E2E] 热点探针：按 1 触发假 id 热点");
                }
                else if (Now - _hotspotAt > 6f)
                {
                    Paths.Log("[E2E] 热点探针结束：没有「等待场景点击」播报");
                    SetPhase(Phase.Done);
                }
                return;
            }

            if (Now - _hotspotDigitAt > 2f)
            {
                for (int i = 0; i < _all.Count; i++)
                {
                    if (_all[i] != null && _all[i].Contains("当前不可点")) { Mark("hotspot"); break; }
                }
                Paths.Log("[E2E] 热点探针结束：播报=" + Ms("hotspot_prompt") + "，不可点提示=" + Ms("hotspot"));
                SetPhase(Phase.Done);
            }
        }
        /// <summary>应用退出前调用：把当前结果落盘，避免游戏自己退出时证据丢失。</summary>
        public void WriteFinal()
        {
            if (_resultWritten) return;
            WriteResult();
            _resultWritten = true;
            Paths.Log("[E2E] 应用退出信号：已写 result.json（phase=" + _phase + "）");
        }

        private void StepDone()
        {
            if (_resultWritten) return;
            WriteResult();
            _resultWritten = true;
            Paths.Log("[E2E] 结果已写入 " + Paths.ResultJson + "，请求游戏退出");
            Application.Quit();
        }

        // ==================== 工具 ====================

        private void SetPhase(Phase p)
        {
            _phase = p;
            _phaseAt = Now;
            _nextActionAt = Now;
            Paths.Log("[E2E] → 阶段 " + p + "（t=" + (Now - _t0).ToString("0.0") + "s）");
        }

        private void Fail(string why)
        {
            if (_done) return;
            _error = why;
            Paths.Log("[E2E] 失败：" + why);
            WriteResult();
            _done = true;
            Application.Quit();
        }

        private void Mark(string key) { _ms[key] = true; }

        private bool Ms(string key)
        {
            bool v;
            return _ms.TryGetValue(key, out v) && v;
        }

        private bool SpeechContains(string needle)
        {
            for (int i = _all.Count - 1; i >= 0; i--)
                if (_all[i].IndexOf(needle, StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        private static bool NameMatches(string name, string target)
        {
            if (string.IsNullOrEmpty(target)) return false;
            return name.Equals(target, StringComparison.OrdinalIgnoreCase) ||
                   name.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void WriteResult()
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append("{\n");
                sb.Append("  \"ok\": ").Append((_error == null && EssentialOk()) ? "true" : "false").Append(",\n");
                sb.Append("  \"error\": ").Append(JsonStr(_error)).Append(",\n");
                sb.Append("  \"phase\": ").Append(JsonStr(_phase.ToString())).Append(",\n");
                sb.Append("  \"elapsedSeconds\": ").Append((Now - _t0).ToString("0.0")).Append(",\n");
                sb.Append("  \"speechLines\": ").Append(_all.Count).Append(",\n");
                sb.Append("  \"dialogueLines\": ").Append(_lineCount).Append(",\n");
                sb.Append("  \"choicesSeen\": ").Append(_choicesSeen).Append(",\n");
                sb.Append("  \"continueClicks\": ").Append(_continueCount).Append(",\n");
                sb.Append("  \"navItems\": [");
                for (int i = 0; i < _itemsSeen.Count; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(JsonStr(_itemsSeen[i]));
                }
                sb.Append("],\n");

                sb.Append("  \"milestones\": {\n");
                int n = 0;
                foreach (var kv in _ms)
                {
                    if (kv.Key.StartsWith("_", StringComparison.Ordinal)) continue;
                    if (n++ > 0) sb.Append(",\n");
                    sb.Append("    ").Append(JsonStr(kv.Key)).Append(": ").Append(kv.Value ? "true" : "false");
                }
                sb.Append("\n  },\n");

                sb.Append("  \"lastLine\": ").Append(JsonStr(_lastLine)).Append(",\n");
                sb.Append("  \"tailSpeech\": [");
                int from = Math.Max(0, _all.Count - 25);
                for (int i = from; i < _all.Count; i++)
                {
                    if (i > from) sb.Append(", ");
                    sb.Append(JsonStr(_all[i]));
                }
                sb.Append("]\n}\n");

                File.WriteAllText(Paths.ResultJson, sb.ToString(), Enc.Utf8);
            }
            catch (Exception e)
            {
                Paths.WriteCrash("result", e.ToString());
            }
        }

        private bool EssentialOk()
        {
            return Ms("startup_hint") && Ms("nav_enter") && Ms("nav_items") && Ms("quit_confirm") &&
                   Ms("quit_cancel_ok") && Ms("start_game") && Ms("story_lines") && Ms("repeat") &&
                   Ms("choice") && Ms("choice_click") && Ms("single_choice") && Ms("single_choice_click") &&
                   Ms("hotspot_prompt") && Ms("hotspot");
        }

        private static string JsonStr(string s)
        {
            if (s == null) return "null";
            var sb = new StringBuilder(s.Length + 8);
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }
    }

    internal static class Env
    {
        public static string S(string name, string dflt)
        {
            string v = Environment.GetEnvironmentVariable(name);
            return string.IsNullOrEmpty(v) ? dflt : v;
        }

        public static float F(string name, float dflt)
        {
            string v = Environment.GetEnvironmentVariable(name);
            float f;
            return float.TryParse(v, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out f) ? f : dflt;
        }
    }
}
