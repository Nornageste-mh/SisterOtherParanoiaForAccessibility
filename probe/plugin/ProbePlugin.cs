using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Naninovel;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SisterOtherParanoiaA11yProbe
{
    /// <summary>
    /// 探针插件（P1）：只做只读观测，用来确认
    ///   1) BepInEx 能挂进《妹妹、他人、妄想症》
    ///   2) 我们打算用的类型 / 事件 / 字段在运行时到底在不在（实查，不猜）
    ///   3) legacy Input 在本作是不是可用（activeInputHandler 实测）
    ///   4) 台词 / 命令 / 选项事件的触发情况（只记结构信息，不记台词原文）
    /// 输出写到游戏目录下的 BepInEx\probe_SisterOtherParanoia.log（纯文本，方便脚本读）。
    ///
    /// 本作是 Naninovel 引擎 —— 与旧骨架（Belfry 专用 Harmony 补丁）不同，
    /// 探针不打任何 Harmony 补丁，事件全部走 Naninovel 公开 API。
    /// </summary>
    [BepInPlugin(Guid, "妹妹、他人、妄想症 A11y Probe", "0.0.0.1")]
    public class ProbePlugin : BaseUnityPlugin
    {
        public const string Guid = "sop.a11y.reader.probe";
        /// <summary>
        /// 是否把场景树里控件上的文字也写进日志。
        /// 默认 false：控件文字很可能就是台词，写进日志再分享出去等于再分发剧本。
        /// </summary>
        internal const bool DumpUiText = false;
        private static ManualLogSource L;
        private static string _dumpPath;

        private void Awake()
        {
            L = Logger;
            _dumpPath = Path.Combine(Paths.GameRootPath, "BepInEx", "probe_SisterOtherParanoia.log");
            File.WriteAllText(_dumpPath, "=== 妹妹、他人、妄想症 A11y Probe ===\n");
            Say("Awake: BepInEx 已挂载，游戏根目录 = " + Paths.GameRootPath);

            ProbeInputMode();
            ReportTypeInventory();

            StartCoroutine(MainLoop());
        }

        internal static void Say(string msg)
        {
            L?.LogInfo(msg);
            try { File.AppendAllText(_dumpPath, msg + "\n", Encoding.UTF8); } catch { }
        }

        // ==================== 输入模式实测 ====================

        private static void ProbeInputMode()
        {
            try
            {
                bool k = UnityEngine.Input.GetKeyDown(KeyCode.None);
                Say("[input] legacy Input.GetKeyDown 可用（activeInputHandler = Both 或 Legacy）: " + k);
            }
            catch (Exception e)
            {
                Say("[input] legacy Input.GetKeyDown 抛异常: " + e.GetType().Name + " —— "
                    + "本作是 InputSystem-only，平台层按键检测需要逐作适配！\n" + e.Message);
            }
        }

        // ==================== 类型 / 事件 / 字段库存清单 ====================

        private static void ReportTypeInventory()
        {
            Say("");
            Say("################ 类型库存清单 ################");

            // --- 游戏本体（Assembly-CSharp）---
            var gameAsm = typeof(nysec.UI.ClickAdvanceTarget).Assembly;
            foreach (string name in new[]
            {
                "nysec.UI.ClickAdvanceTarget", "CustomCommands.WaitClick",
                "CustomCommands.HiyakawaFlowCommand", "nysec.UI.HiyakawaInputUI",
                "SimpleCustomRevealableTextPrinterPanel", "Naninovel.TextSideUI",
                "CustomCommands.SetRevealSpeed", "CustomCommands.SetMaxRevealDelay"
            })
            {
                var t = gameAsm.GetType(name);
                if (t == null) { Say($"[type] {name}: 未找到"); continue; }
                var ms = t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                          .Where(m => !m.IsSpecialName).Select(m => m.Name).Distinct().OrderBy(x => x).ToArray();
                Say($"[type] {name}: OK  方法: {string.Join(", ", ms)}");
            }

            // --- ClickAdvanceTarget 的关键私有字段（主补丁要用反射写）---
            var cat = gameAsm.GetType("nysec.UI.ClickAdvanceTarget");
            if (cat != null)
            {
                foreach (string f in new[] { "registry", "clickedThisFrame" })
                {
                    var fi = cat.GetField(f, BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);
                    Say(fi != null
                        ? $"[field] ClickAdvanceTarget.{f}: OK ({fi.FieldType.Name}, static={fi.IsStatic})"
                        : $"[field] ClickAdvanceTarget.{f}: **未找到**（反射会失败）");
                }
            }

            // --- Naninovel 运行时（Elringus）---
            var naniAsm = typeof(Engine).Assembly;
            foreach (string name in new[]
            {
                "Naninovel.Engine", "Naninovel.ITextPrinterManager", "Naninovel.IScriptPlayer",
                "Naninovel.IChoiceHandlerManager", "Naninovel.IChoiceHandlerActor",
                "Naninovel.ChoiceHandlerPanel", "Naninovel.ChoiceState", "Naninovel.IInputManager",
                "Naninovel.IUIManager", "Naninovel.IManagedUI"
            })
            {
                var t = naniAsm.GetType(name);
                if (t == null) { Say($"[nani] {name}: 未找到"); continue; }
                var evs = t.GetEvents(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                           .Select(e => e.Name).OrderBy(x => x).ToArray();
                var ps = t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                          .Select(p => p.Name).OrderBy(x => x).ToArray();
                Say($"[nani] {name}: OK  事件: [{string.Join(", ", evs)}]  属性: [{string.Join(", ", ps)}]");
            }

            // HandleChoice（程序化选中）必须在
            var actor = naniAsm.GetType("Naninovel.IChoiceHandlerActor");
            if (actor != null)
            {
                var m = actor.GetMethod("HandleChoice", new[] { typeof(string) });
                Say(m != null ? "[nani] IChoiceHandlerActor.HandleChoice(string): OK"
                              : "[nani] IChoiceHandlerActor.HandleChoice(string): **未找到**");
            }
        }

        // ==================== 主循环：引擎就绪后挂事件 + 轮询 ====================

        private bool _hooked;
        private int _lineCount;

        private IEnumerator MainLoop()
        {
            yield return new WaitForSeconds(8f);
            DumpScenes();

            // 等 Naninovel 引擎初始化
            float deadline = Time.realtimeSinceStartup + 60f;
            while (!_hooked && Time.realtimeSinceStartup < deadline)
            {
                yield return new WaitForSeconds(1f);
                try
                {
                    if (!Engine.Initialized) continue;
                    HookNaninovel();
                    _hooked = true;
                    Say("[nani] Engine.Initialized = true，事件已挂载");
                }
                catch (Exception e)
                {
                    Say("[nani] Engine 访问异常: " + e.Message);
                }
            }
            if (!_hooked) Say("[nani] 60 秒内 Engine 未初始化（可能停在启动画面）");

            yield return new WaitForSeconds(20f);
            DumpScenes();

            // 选项轮询（只记结构，不记文本）
            while (true)
            {
                yield return new WaitForSeconds(2f);
                if (!_hooked) continue;
                try
                {
                    var mgr = Engine.GetService<IChoiceHandlerManager>();
                    if (mgr == null) continue;
                    int total = 0;
                    var sb = new StringBuilder();
                    foreach (var actor in mgr.Actors)
                    {
                        var cha = actor as IChoiceHandlerActor;
                        if (cha == null) continue;
                        foreach (var c in cha.Choices)
                        {
                            total++;
                            string s = c.Summary;   // LocalizableText → string
                            sb.Append($"[choice] id={c.Id} locked={c.Locked} len={s?.Length ?? 0}\n");
                        }
                    }
                    if (total > 0) Say($"---- 当前选项 {total} 项 ----\n" + sb.ToString().TrimEnd());
                }
                catch (Exception e)
                {
                    Say("[choice] 轮询异常: " + e.Message);
                }
            }
        }

        /// <summary>
        /// 探针只记录**结构信息**（类型、长度、有没有锁、事件触发次数），
        /// 绝不把台词原文写进日志：台词是游戏剧本，落到日志再被提交进版本库
        /// 就等于再分发。验证朗读通路不需要原文，只需要长度和标志位。
        /// </summary>
        private void HookNaninovel()
        {
            var printer = Engine.GetService<ITextPrinterManager>();
            printer.OnPrintStarted += args =>
            {
                _lineCount++;
                string raw = args.Message.Text;
                string author = "";
                bool hasAuthor = args.Message.Author.HasValue;
                if (hasAuthor)
                {
                    var a = args.Message.Author.Value;
                    author = string.IsNullOrEmpty(a.Label) ? a.Id : a.Label;
                }
                Say($"[hook] OnPrintStarted #{_lineCount} len={raw?.Length ?? 0} append={args.Append} "
                    + $"hasAuthor={hasAuthor} authorLen={author?.Length ?? 0}");
            };

            var player = Engine.GetService<IScriptPlayer>();
            player.OnCommandExecutionStart += command =>
            {
                string t = command != null ? command.GetType().FullName : "(null)";
                Say("[hook] OnCommandExecutionStart: " + t);
            };
            player.OnSkip += on => Say("[hook] OnSkip: " + on);
            player.OnWaitingForInput += on => Say("[hook] OnWaitingForInput: " + on);
            player.OnPlay += script => Say("[hook] OnPlay: " + (script != null ? script.name : "(null)"));
            player.OnStop += script => Say("[hook] OnStop: " + (script != null ? script.name : "(null)"));
        }

        // ==================== 场景树转储 ====================

        private static void DumpScenes()
        {
            Say("");
            Say("################ 场景树转储 " + DateTime.Now.ToString("HH:mm:ss") + " ################");
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var sc = SceneManager.GetSceneAt(i);
                if (!sc.isLoaded) continue;
                Say($"===== Scene[{i}] {sc.name} (rootObjects={sc.rootCount}) =====");
                foreach (var go in sc.GetRootGameObjects())
                    Walk(go.transform, 0);
            }
            var all = Resources.FindObjectsOfTypeAll<MonoBehaviour>();
            var byType = all.Where(m => m != null)
                            .GroupBy(m => m.GetType().Name)
                            .OrderByDescending(g => g.Count())
                            .Take(60);
            Say("---- 活着的 MonoBehaviour 类型（Top60）----");
            foreach (var g in byType) Say($"  {g.Key} x{g.Count()}");
        }

        private static void Walk(Transform t, int depth)
        {
            if (depth > 6) return;
            var go = t.gameObject;
            var sb = new StringBuilder();
            sb.Append(new string(' ', depth * 2));
            sb.Append(go.activeSelf ? "+ " : "- ");
            sb.Append(t.name);
            var comps = go.GetComponents<Component>()
                           .Where(c => c != null)
                           .Select(c => c.GetType().Name)
                           .Where(n => n != "Transform" && n != "RectTransform" && n != "CanvasRenderer");
            string cs = string.Join(",", comps);
            if (cs.Length > 0) sb.Append("  [" + cs + "]");
            if (DumpUiText)
            {
                var tmp = go.GetComponent<TMP_Text>();
                if (tmp != null && !string.IsNullOrEmpty(tmp.text))
                {
                    string txt = tmp.text.Replace("\n", "\\n");
                    if (txt.Length > 60) txt = txt.Substring(0, 60) + "…";
                    sb.Append("  text=\"" + txt + "\"");
                }
                var ui = go.GetComponent<Text>();
                if (ui != null && !string.IsNullOrEmpty(ui.text))
                {
                    string txt = ui.text.Replace("\n", "\\n");
                    if (txt.Length > 60) txt = txt.Substring(0, 60) + "…";
                    sb.Append("  legacyText=\"" + txt + "\"");
                }
            }
            Say(sb.ToString());
            for (int i = 0; i < t.childCount; i++)
                Walk(t.GetChild(i), depth + 1);
        }
    }
}
