using System;
using Naninovel;

namespace SisterOtherParanoiaA11y
{
    /// <summary>
    /// 台词朗读（L3）—— Naninovel 公开事件版。
    ///
    /// 本作是 Naninovel 引擎（Elringus 版，实查：Elringus.Naninovel.Runtime.dll）。
    /// 对话框是标准 RevealableTextPrinterPanel 的薄子类
    /// （SimpleCustomRevealableTextPrinterPanel，反编译实查），所以标准事件通路可用：
    ///
    ///   ITextPrinterManager.OnPrintStarted(PrintMessageArgs)
    ///     · args.Message.Text —— LocalizableText，隐式转 string 即本地化后的最终文本
    ///     · args.Message.Author —— HasValue / Value.Label / Value.Id（旁白无 Author）
    ///     · args.Append —— true 表示往当前行尾追加
    ///
    /// 这条通路旧模组 1.2.0 已在实机跑通过（vibe coding 版的 GameHooks.OnPrintStarted），
    /// 本作重做时按 Framework 纪律以反编译实查复核了签名（ilspycmd 反编译
    /// Elringus.Naninovel.Runtime.dll：event Action<PrintMessageArgs> OnPrintStarted）。
    ///
    /// 配音：本作剧本 75 个命令类里**没有 PlayVoice 命令**（P0 全量扫描实查），
    /// 因此 v1 全部台词都朗读，不存在「无配音行」的判定问题。
    /// 若实机发现有配音（走别的机制），再回来加 HasVoice 判定。
    /// </summary>
    internal static class Reader
    {
        private static ITextPrinterManager _printer;
        private static IScriptPlayer _player;
        private static bool _attached;
        private static bool _skipping;

        // 重读缓冲：最近一次完整台词（speaker 前缀不进缓冲，Repeat 时再拼）
        private static string _buffer = "";
        private static string _lastSpeaker = "";

        public static void Attach()
        {
            if (_attached) return;
            try
            {
                _printer = Engine.GetService<ITextPrinterManager>();
                _printer.OnPrintStarted += OnPrintStarted;
                _player = Engine.GetService<IScriptPlayer>();
                _player.OnSkip += OnSkip;
                _attached = true;
                Plugin.Log.LogInfo("[Reader] 已挂载 Naninovel 事件。");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[Reader] Attach 失败: " + e);
            }
        }

        public static void Detach()
        {
            if (!_attached) return;
            try { if (_printer != null) _printer.OnPrintStarted -= OnPrintStarted; } catch { }
            try { if (_player != null) _player.OnSkip -= OnSkip; } catch { }
            _attached = false;
        }

        private static void OnPrintStarted(PrintMessageArgs args)
        {
            try
            {
                string raw = args.Message.Text;   // LocalizableText → string 隐式转换
                string text = TextProc.Clean(raw);
                if (!TextProc.ShouldRead(text)) return;

                // Append：往同一行追加（本作存在 MaxRevealDelay / SetRevealSpeed
                // 命令，逐字显示可能拆多段）——追加进缓冲，避免重读只念半句。
                if (args.Append) _buffer += text;
                else _buffer = text;

                // 说话人：本作作者标签是普通文字；Label 空则用 Id
                _lastSpeaker = "";
                if (args.Message.Author.HasValue)
                {
                    var a = args.Message.Author.Value;
                    string label = a.Label;
                    _lastSpeaker = TextProc.Speaker(string.IsNullOrWhiteSpace(label) ? a.Id : label);
                }

                // 快进期间不念（否则刷屏），停快进时由 OnSkip(false) 补念
                if (_skipping) return;

                if (Plugin.CfgReadLines != null && !Plugin.CfgReadLines.Value) return;
                Say(_lastSpeaker, text);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Reader] OnPrintStarted 异常: " + e.Message);
            }
        }

        private static void OnSkip(bool skipping)
        {
            _skipping = skipping;
            if (skipping) return;
            // 快进停下：补念停在的那一句（屏幕上是什么，读屏用户完全不知道）
            bool announce = Plugin.CfgAnnounceOnSkipStop == null || Plugin.CfgAnnounceOnSkipStop.Value;
            if (announce && !string.IsNullOrEmpty(_buffer)
                && (Plugin.CfgReadLines == null || Plugin.CfgReadLines.Value))
            {
                Say(_lastSpeaker, _buffer);
            }
        }

        private static void Say(string speaker, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            Speech.Speak(speaker.Length > 0 ? speaker + "：" + text : text, true);
        }

        /// <summary>Backspace：重读最近一条台词。</summary>
        public static void Repeat()
        {
            if (string.IsNullOrEmpty(_buffer))
            {
                Speech.Speak("没有可以重读的内容。", true);
                return;
            }
            Say(_lastSpeaker, _buffer);
        }
    }
}
