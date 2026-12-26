using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace SisterOtherParanoiaA11y
{
    /// <summary>
    /// 《妹妹、他人、妄想症》读屏无障碍补丁 —— 逐作层入口（L3）。
    ///
    /// 平台层（Speech / Nvda / Sapi / Zdsr / UiNav / KeyEdge / Hotkey / Repeat）
    /// 从 A11yFramework 整份拷来，一行都不要改；本文件负责：
    ///   1) 注册配置项（「朗读」「界面导航」「其它」三组）
    ///   2) 把配置与钩子填进 A11yHost（契约层）
    ///   3) Naninovel 事件的挂载调度（引擎初始化完成后）
    ///
    /// === 补丁点一览（方法名全部来自反编译实查 / ilspycmd）===
    ///
    ///   功能                          挂载点（实查来源）
    ///   --------------------------    ------------------------------------------
    ///   台词朗读                      Naninovel 公开事件 ITextPrinterManager.OnPrintStarted
    ///                                 （ilspycmd 反编译 Elringus.Naninovel.Runtime.dll）
    ///   选项朗读 + 数字键 1-9 选择    Naninovel 公开事件 + IChoiceHandlerActor.HandleChoice
    ///                                 （同上；旧模组 1.2.0 实机跑通同款轮询）
    ///   场景热点点击（本作特有形态）  IScriptPlayer.OnCommandExecutionStart
    ///                                 （command is CustomCommands.WaitClick）+ 反射
    ///                                 nysec.UI.ClickAdvanceTarget.registry / clickedThisFrame
    ///   菜单 / 存读档 / 设置键盘导航  无挂载点：UiNav 每帧扫描 Selectable
    ///   限时选择                      **本作 v1 未接入**：P0 全库扫描未发现限时选项机制
    ///                                 （全库 4 处 @choice 无时长参数；Naninovel 标准
    ///                                 选项不带倒计时），待 P1 探针 / 实机复核。
    ///
    /// ★ 本作**一个 Harmony 补丁都不需要**：与 Belfry（需要 Harmony 打断
    ///   DialogueCommandExecutor）不同，本作是 Naninovel 引擎，台词 / 选项 / 命令
    ///   全部有公开事件；「拦住游戏推进」用 IInputManager.ProcessInput（见下）。
    ///   保留 PatchAll 骨架只为后续补丁留位置。
    ///
    /// ★ EventSystem.sendNavigationEvents 判定（流水线要求逐作判定）：
    ///   本作**用**选中态（ChoiceHandlerPanel.FocusAddedButton → EventUtils.Select
    ///   选中第一个选项按钮，反编译实查），所以**不能**常驻关
    ///   sendNavigationEvents；只在导航模式接管时由 UiNav 掐 submit 通路
    ///   （A11yHost.ShouldMuteUnitySubmit）。
    /// </summary>
    [BepInPlugin(Guid, "妹妹、他人、妄想症 A11y Reader", "0.2.0.1")]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "sop.a11y.reader";

        internal static ManualLogSource Log;

        // ==================== 配置项 ====================
        //
        // 组名与项名沿用三姊妹作（流水线 §6 P2）：玩家在几个补丁之间切换不用重新学。
        // 中文说明里写实测数字 —— 本作数字来自 P0 全库扫描（107 剧本 / 3227 行台词 /
        // 4 处 @choice / 47 处 @waitClick，统计口径见仓库根 无障碍可行性验证.md）。

        // ---- 朗读 ----
        internal static ConfigEntry<bool> CfgReadLines;
        internal static ConfigEntry<bool> CfgSpeakName;
        internal static ConfigEntry<bool> CfgReadChoices;
        internal static ConfigEntry<bool> CfgChoiceHotkeys;
        internal static ConfigEntry<bool> CfgReadHotspots;
        internal static ConfigEntry<bool> CfgReadInWorld;
        internal static ConfigEntry<bool> CfgSceneCues;
        internal static ConfigEntry<bool> CfgAudioDescription;
        internal static ConfigEntry<bool> CfgAnnounceOnSkipStop;
        internal static ConfigEntry<string> CfgRepeatKey;
        internal static ConfigEntry<string> CfgSpeechBackend;

        // ---- 界面导航 ----
        internal static ConfigEntry<bool> CfgNativeFocus;
        internal static ConfigEntry<bool> CfgMenuNav;
        internal static ConfigEntry<string> CfgNavKey;
        internal static ConfigEntry<bool> CfgNavBlockGame;
        internal static ConfigEntry<bool> CfgSortByPosition;
        internal static ConfigEntry<bool> CfgVisibleOnly;
        internal static ConfigEntry<bool> CfgQuitConfirm;
        internal static ConfigEntry<string> CfgQuitNames;
        internal static ConfigEntry<string> CfgExcludeNames;

        // ---- 其它 ----
        internal static ConfigEntry<bool> CfgStartupHint;
        internal static ConfigEntry<bool> CfgDiagLog;

        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;
            A11yHost.Log = Logger;

            // ================================================================
            // 1) 配置项 —— 三组组名固定，项名沿用三姊妹作
            // ================================================================
            CfgReadLines = Config.Bind("朗读", "朗读剧情台词", true,
                "朗读 Naninovel 打印机里的台词。\n" +
                "本作剧本全库 107 个剧本、3227 行台词（P0 统计）。\n" +
                "注意：本作剧本里没有配音命令（P0 实查无 PlayVoice），全部台词都要靠朗读。");

            CfgSpeakName = Config.Bind("朗读", "朗读时带上说话人", true,
                "在台词前加上说话人名字（取自 Naninovel 作者标签）。旁白没有名字，不加前缀。");

            CfgReadChoices = Config.Bind("朗读", "朗读选项", true,
                "出现选项时把全部选项一次念完并编号。\n" +
                "本作全库共 4 处选择（P0 统计）：都是 Naninovel 标准选项，灰色未解锁项会标注。");

            CfgChoiceHotkeys = Config.Bind("朗读", "数字键选择选项", true,
                "用数字键 1-9 选择对应编号的选项；未解锁的会播报「未解锁」。\n" +
                "锁定的选项不会替你点（无障碍不许扩大可达范围）。");

            CfgReadHotspots = Config.Bind("朗读", "场景热点播报", true,
                "遇到场景点击热点（@waitClick）时播报「等待场景点击」，并可用数字键 1-9 触发。\n" +
                "本作全库共 47 处（P0 统计）。鼠标操作完全不受影响。");

            CfgReadInWorld = Config.Bind("朗读", "世界物件播报", true,
                "剧情画面里那些「看得见、点得到、但不是按钮」的物件（世界脚本触发器、星星、\n" +
                "悬停触发器等）出现时播报，并可用数字键 1-9 触发。\n" +
                "这些物件不是 uGUI 控件，菜单导航扫不到；本作的探索段落全靠它们推进。\n" +
                "触发走游戏自己的点击入口，不模拟鼠标。");

            CfgSceneCues = Config.Bind("朗读", "交互界面提示", true,
                "当游戏弹出蜘蛛网、商店、手机、画面调查、读心输入或制作人员名单等界面时，\n" +
                "温和播报提示（不打断上一句台词），避免剧情停住时一片安静。");

            CfgAudioDescription = Config.Bind("朗读", "场景画面描述（口述影像）", true,
                "参考无障碍电影口述影像实践，在关键视觉与调查场景展开时插播客观、简练、\n" +
                "不剧透的画面构图描述（不打断台词），并跟随游戏语言自动切换中 / 日 / 英。");

            CfgAnnounceOnSkipStop = Config.Bind("朗读", "快进停止时补念当前句", true,
                "快进停下来时把停在的那一句补念出来。\n" +
                "快进期间补丁不朗读（否则刷屏），停下来那一刻屏幕上是什么，读屏用户完全不知道 —— 这一项补这个缺口。");

            CfgRepeatKey = Config.Bind("朗读", "重读按键", "Backspace",
                "重新朗读最近一条台词（有选项时重播选项列表）的按键。填 KeyCode 名称。\n" +
                "警告：不要填游戏原生占用的键（见 README「游戏原生占用的键」）。");

            CfgSpeechBackend = Config.Bind("朗读", "语音后端", "自动",
                "用哪个后端朗读。默认「自动」按 Tolk → NVDA → 争渡 → SAPI 挑第一个可用的。\n" +
                "可以填：自动 / Tolk / NVDA / 争渡 / SAPI。\n" +
                "钉死的后端不可用时**不会**回退 —— 这是刻意的，用于排查。");

            CfgNativeFocus = Config.Bind("界面导航", "原生焦点键盘操作（无模式）", true,
                "遵循 Framework 第 0 条纪律（B/C 路线）：菜单、蜘蛛网、商店、手机、画面调查、\n" +
                "读心输入等界面打开时，直接用方向键移动游戏原生 EventSystem 焦点并朗读、回车/空格确认，\n" +
                "无需先按任何模式开关键；普通剧情期间不拦截输入。");

            CfgMenuNav = Config.Bind("界面导航", "遗留菜单导航模式（UiNav）", false,
                "0.2.x 遗留方案（默认关闭）：需按组合键进入/退出独立的扫屏导航模式。\n" +
                "仅在原生焦点操作无法覆盖某个极特殊界面时作为兜底启用。\n" +
                "  导航开关键  进入 / 退出导航模式（默认 Ctrl+Alt+Shift+R）\n" +
                "  上 / 下      上一项 / 下一项\n" +
                "  左 / 右      调整滑条\n" +
                "  回车 / 空格  激活\n" +
                "  Home / End   第一项 / 最后一项");

            CfgNavKey = Config.Bind("界面导航", "导航模式开关键", "Ctrl+Alt+Shift+R",
                "进入 / 退出菜单导航模式的按键。写法：单键写 KeyCode 名（如 F9），组合键用 +\n" +
                "连接，修饰键写 Alt / Ctrl / Shift（如 Ctrl+Alt+R）。\n" +
                "**强烈建议用组合键**：游戏自己大量占用 Tab（Naninovel 默认 UI 键位 +\n" +
                "本作自定义界面切换），单独一个 Tab 会两边互相抢，玩家想切界面时会误开关导航；\n" +
                "单键还可能和游戏按键或 F9（切换语音后端）撞车。程序对单键只写一条警告日志，\n" +
                "不阻止（确实想用单键，冲突就得自己扛）。\n" +
                "留空 = 停用这个开关（此时无法按键进入导航模式；退出导航按同一组合键）。");

            CfgNavBlockGame = Config.Bind("界面导航", "导航时禁用游戏输入", true,
                "在导航模式期间暂停 Naninovel 的输入（防止空格推进剧情）。\n" +
                "退出导航模式立即恢复。");

            CfgSortByPosition = Config.Bind("界面导航", "按屏幕位置排序控件", true,
                "按控件在屏幕上的位置排序（先上后下、同一行先左后右），让「第几项」和画面对得上。\n" +
                "关掉则改回按渲染层级（兄弟节点序号）排序。");

            CfgVisibleOnly = Config.Bind("界面导航", "只导航看得见的控件", true,
                "只把画面上真正能看到、能点到的控件纳入导航。\n" +
                "只有在发现正常按钮被误排除时才需要关掉。");

            CfgQuitConfirm = Config.Bind("界面导航", "退出前二次确认", true,
                "在导航模式下激活下面列出的控件会先朗读一次确认，再按一次才真的执行；\n" +
                "按方向键即取消。");

            CfgQuitNames = Config.Bind("界面导航", "退出确认对象名", "ExitButton",
                "哪些控件需要二次确认，按 Unity 里的对象名**全等**匹配（不是正则）。\n" +
                "名字从实机场景树与 E2E 实查（标题画面退出按钮为 ExitButton）。多个名字用逗号分隔；留空则关闭。");

            CfgExcludeNames = Config.Bind("界面导航", "排除的对象名",
                "Scrollbar,Scrollbar Vertical,Scrollbar Horizontal," +
                "SceneAssistantUI,ScriptNavigatorUI,ExternalScriptsUI," +
                "ColorPicker,ColorField,VariableInputUI," +
                "NumericVariableField,UnlockableField,ScrollableInputField," +
                "ScriptField,SliderField,StringVariableField,FloatField,ToggleField," +
                "DropdownField,ListField,PlayScriptButton",
                "这些对象**及其整棵子树**里的控件不纳入导航（按祖先链匹配，**全等**比较，不是正则）。\n" +
                "默认排除三类：\n" +
                "  · 滚动条 —— 滚动请用 PageUp / PageDown，滚动条本身只会占位置；\n" +
                "  · Naninovel 的开发者调试界面（SceneAssistantUI / ScriptNavigatorUI /\n" +
                "    ExternalScriptsUI）与取色器（ColorPicker / ColorField）；\n" +
                "  · 调试界面里的各种字段控件（变量输入、数值字段、下拉、开关等）——\n" +
                "    它们平时是隐藏的，露出来也只会让读屏用户在「第几项」里数到一堆没用的东西。\n" +
                "名字全部实查自 Addressables 里的 UI 预制体清单（60 个根面板；调查清单是\n" +
                "开发者本地产物，不入库），不是猜的。多个名字用逗号分隔；清空则不过滤。");


            CfgStartupHint = Config.Bind("其它", "启动时播报", true,
                "游戏启动后朗读一句「无障碍补丁已加载」和快捷键提示，用来确认读屏通路是通的。");

            CfgDiagLog = Config.Bind("其它", "界面诊断日志", false,
                "把进入导航模式时扫描到的控件全部写进 LogOutput.log。\n" +
                "排查完请关掉，否则日志会变得很大。\n" +
                "注意：日志可能含台词相关对象名，**不要公开**（IP 红线，见 README）。");

            // ================================================================
            // 2) 契约层 —— 平台层唯一看得见的东西
            // ================================================================
            A11yHost.CfgSpeechBackend    = CfgSpeechBackend;
            A11yHost.CfgDiagLog          = CfgDiagLog;
            A11yHost.CfgVisibleOnly      = CfgVisibleOnly;
            A11yHost.CfgSortByPosition   = CfgSortByPosition;
            A11yHost.CfgExcludeNames     = CfgExcludeNames;
            A11yHost.CfgQuitConfirm      = CfgQuitConfirm;
            A11yHost.CfgQuitNames        = CfgQuitNames;

            A11yHost.DiagOn              = CfgDiagLog != null && CfgDiagLog.Value;

            A11yHost.BlockGameAdvance    = () => UiNav.BlockGameAdvance;
            A11yHost.ShouldMuteUnitySubmit = () => UiNav.ShouldMuteUnitySubmit;

            // 四个逐作标签钩子（v0.1.0.2 起启用）：不填时界面导航会念对象名
            // 与类型名（SkipButton、Object1、GrandEnd…），实测反馈「ID/函数名/对象名」。
            // 表里每一条的依据见 UiNav.Game.cs 的注释与开发者本地调查清单（不入库）。
            A11yHost.GameTextIsNoise    = UiNav.GameTextIsNoise;
            A11yHost.GameLabelOf        = UiNav.GameLabelOf;
            A11yHost.GameGroupName      = UiNav.GameGroupName;
            A11yHost.GameGroupPriority  = UiNav.GameGroupPriority;

            // 导航开关键钩子（v0.1.0.2 起启用）：平台层原来写死 Tab，本作 Tab 被
            // 界面切换占用，必须在逐作层换成组合键。这里把它交给配置项。
            A11yHost.GameNavTogglePressed = () =>
            {
                if (CfgMenuNav == null || !CfgMenuNav.Value) return false;
                string spec = CfgNavKey != null ? CfgNavKey.Value : "";
                return Hotkey.Down(spec);
            };

            // 单键导航开关键只警告、不阻止：Hotkey.Parse 本来就接受单键，文档建议组合键
            // 但玩家可能有自己的理由。警告写进 LogOutput.log，排查「按 F9 导航和切后端
            // 一起触发」这类怪现象时能直接看到根因。
            try
            {
                string navSpec = CfgNavKey != null ? CfgNavKey.Value : "";
                Hotkey.Spec navProbe;
                if (!string.IsNullOrWhiteSpace(navSpec)
                    && Hotkey.Parse(navSpec, out navProbe, out _)
                    && !navProbe.Alt && !navProbe.Ctrl && !navProbe.Shift)
                {
                    Logger.LogWarning("导航开关键「" + navSpec.Trim() + "」是单键，"
                        + "可能与游戏按键或 F9（切换语音后端）冲突；建议改成组合键，"
                        + "例如 Ctrl+Alt+Shift+R。");
                }
            }
            catch (Exception) { }

            // 每帧入口：无模式原生焦点（默认）+ 遗留 UiNav（默认关）+ 选项轮询。
            A11yHost.TickUiNav = () =>
            {
                A11yHost.DiagOn = CfgDiagLog != null && CfgDiagLog.Value;  // 允许运行时改配置
                if (CfgMenuNav != null && CfgMenuNav.Value) UiNav.Update();
                if (_naniReady)
                {
                    NativeFocus.Update();
                    Choices.Update();
                }
            };

            A11yHost.Validate();

            // ================================================================
            // 3) 语音后端
            // ================================================================
            try
            {
                Speech.Init(A11yHost.Log);
                if (Speech.Current == Speech.Backend.None)
                    Logger.LogWarning("语音不可用: " + Speech.LastError);
                else
                    Logger.LogInfo("语音后端就绪: " + Speech.BackendName);
            }
            catch (Exception e)
            {
                Logger.LogWarning("语音初始化异常: " + e.Message);
            }

            // ================================================================
            // 4) Harmony —— v1 没有补丁点（全部走 Naninovel 公开事件），留骨架
            // ================================================================
            _harmony = new Harmony(Guid);
            try
            {
                _harmony.PatchAll(typeof(Patches));
                Logger.LogInfo("Harmony 补丁已应用（当前为空补丁集）。");
            }
            catch (Exception e)
            {
                // ★ PatchAll 抛异常时其他补丁仍然生效 —— 必须 LogError 不能吞
                Logger.LogError("Harmony 补丁失败: " + e);
            }
        }

        // ==================== 每帧 ====================

        private bool _naniReady;
        private bool _updateErrorLogged;
        private bool _processBlocked;
        private bool _processBeforeBlock;   // 进入导航阻塞前游戏自己的 ProcessInput 值
        private bool _hintDone;
        private float _startTime;

        private void Update()
        {
            try
            {
                // Naninovel 引擎初始化完成后一次性挂事件
                if (!_naniReady && Naninovel.Engine.Initialized)
                {
                    _naniReady = true;
                    Reader.Attach();
                    Choices.Attach();
                    Hotspots.Attach();
                    HoverText.Attach();
                    SceneCue.Attach();
                    NativeFocus.Attach();
                    _startTime = Time.unscaledTime;
                }

                if (A11yHost.TickUiNav != null) A11yHost.TickUiNav();
                InWorld.Tick();

                UpdateInputBlock();

                HandleDigitKeys();
                HandleRepeatKey();
                HandleBackendKey();
                HandleStartupHint();
            }
            catch (Exception e)
            {
                // 每帧异常不能刷屏：只记一次
                if (!_updateErrorLogged)
                {
                    _updateErrorLogged = true;
                    Logger.LogError("[Plugin] Update 异常: " + e);
                }
            }
        }

        /// <summary>
        /// 导航模式期间禁用 Naninovel 输入（防空格推进剧情）。
        /// 进入时记下游戏自己的 ProcessInput 值，退出时**原样恢复**：
        /// 若进入前游戏已设为 false（WaitClick 等），恢复 false，绝不替游戏打开输入。
        /// </summary>
        private void UpdateInputBlock()
        {
            if (!_naniReady) return;
            bool want = UiNav.Active && (CfgNavBlockGame == null || CfgNavBlockGame.Value);
            if (want == _processBlocked) return;
            try
            {
                var input = Naninovel.Engine.GetService<Naninovel.IInputManager>();
                if (want)
                {
                    if (!_processBlocked) _processBeforeBlock = input.ProcessInput;
                    input.ProcessInput = false;
                    _processBlocked = true;
                }
                else
                {
                    // 原样恢复进入前的值：进入前游戏自己就是 false（WaitClick 等），
                    // 就还它 false —— 旧代码无条件置 true，会替游戏把输入打开。
                    if (!input.ProcessInput) input.ProcessInput = _processBeforeBlock;
                    _processBlocked = false;
                }
            }
            catch (Exception e)
            {
                Logger.LogWarning("[Plugin] ProcessInput 控制异常: " + e.Message);
            }
        }

        /// <summary>
        /// 数字键 1-9：有选项 → 选选项；无选项且 @waitClick 在等 → 触发场景热点；
        /// 都没有 → 触发世界物件（InWorld）。
        /// 导航模式下不响应（数字键交给 UiNav / 输入框打字）。
        /// </summary>
        private void HandleDigitKeys()
        {
            if (!_naniReady || UiNav.Active) return;
            for (int n = 1; n <= 9; n++)
            {
                if (!KeyEdge.DigitPressed(n)) continue;
                if (Choices.HasChoices) Choices.HandleDigit(n);
                else if (!Hotspots.HandleDigit(n)) InWorld.HandleDigit(n);
                return;
            }
        }

        private void HandleRepeatKey()
        {
            KeyCode k = KeyEdge.Parse(CfgRepeatKey.Value);
            if (k == KeyCode.None || !KeyEdge.Pressed(k)) return;
            // 统一走 L1 重读缓冲区；超长句自动分段排队重读，避免截断。
            SpeechQueue.ReplayCurrent();
        }

        private void HandleBackendKey()
        {
            // F9：循环切换语音后端（三姊妹作统一）
            if (!KeyEdge.Pressed(KeyCode.F9)) return;
            Repeat.Say(Speech.CycleAvailable(), true);
        }

        private void HandleStartupHint()
        {
            if (_hintDone || !_naniReady) return;
            if (!(CfgStartupHint == null || CfgStartupHint.Value)) { _hintDone = true; return; }
            // 6 秒后播报（等启动画面稳定）
            if (Time.unscaledTime - _startTime < 6f) return;
            _hintDone = true;
            string navKey = CfgNavKey != null ? CfgNavKey.Value.Trim() : "";
            bool menuNav = CfgMenuNav == null || CfgMenuNav.Value;
            bool choiceHotkeys = CfgChoiceHotkeys == null || CfgChoiceHotkeys.Value;
            string repeatKey = CfgRepeatKey != null ? CfgRepeatKey.Value.Trim() : "";
            Hotkey.Spec _;
            string _why;
            bool repeatValid = Hotkey.Parse(repeatKey, out _, out _why);

            // 提示语跟着玩家真实配置走：重读键是配置项（默认 Backspace），
            // 数字键选择与菜单导航都能被关掉 —— 写死「退格键」会念错（审计发现）。
            string hint = "无障碍补丁已加载。";
            bool hasClause = false;
            bool nativeFocus = CfgNativeFocus == null || CfgNativeFocus.Value;
            if (nativeFocus) { hint += "界面内直接用方向键与回车操作"; hasClause = true; }
            else if (menuNav && navKey.Length > 0) { hint += navKey + " 进入菜单导航"; hasClause = true; }
            if (choiceHotkeys) { hint += hasClause ? "，数字键选择选项" : "数字键选择选项"; hasClause = true; }
            if (repeatValid) { hint += hasClause ? "，" + repeatKey + " 重读当前内容" : repeatKey + " 重读当前内容"; }
            hint += "。";
            Repeat.Say(hint, true);
        }

        private void OnDestroy()
        {
            try { Reader.Detach(); } catch { }
            try { Choices.Detach(); } catch { }
            try { Hotspots.Detach(); } catch { }
            try { HoverText.Detach(); } catch { }
            try { SceneCue.Detach(); } catch { }
            try { NativeFocus.Detach(); } catch { }
            try
            {
                if (_processBlocked)
                {
                    var input = Naninovel.Engine.GetService<Naninovel.IInputManager>();
                    if (!input.ProcessInput) input.ProcessInput = _processBeforeBlock;
                    _processBlocked = false;
                }
            }
            catch { }
            try { Speech.Shutdown(); } catch { }
            try { _harmony?.UnpatchSelf(); } catch { }
            try { A11yHost.Clear(); } catch { }
        }
    }

    // ========================================================================
    // Harmony 补丁点。v1 为空：本作全部功能走 Naninovel 公开事件 + UiNav 轮询，
    // 不需要打断游戏方法。后续若有需要（例如限时选择延长倒计时），在这里加：
    //
    // [HarmonyPatch(typeof(<本作类型>), nameof(<本作方法>))]
    // [HarmonyPrefix]
    // private static void ...（方法名必须来自反编译实查，G2：前缀参数名与运行时一致）
    //
    // G1 红线：迭代器方法绝不能用「Prefix 返回 false 跳过」，只能改 ref 参数。
    // ========================================================================
    internal static class Patches
    {
    }
}
