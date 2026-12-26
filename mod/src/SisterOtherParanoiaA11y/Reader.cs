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
    ///
    /// ★ 朗读与重读**全部走 L1 的 Repeat（重读缓冲区）**，本文件不许直接 Speech.Speak：
    ///   逐作层自己另存一份「最近一句」就会让重读键念不到选项/热点/物件
    ///   （《钟塔》0.1.0.1、《妹控计划》0.1.0.0 踩的是同一个坑）。
    /// </summary>
    internal static class Reader
    {
        private static ITextPrinterManager _printer;
        private static IScriptPlayer _player;
        private static bool _attached;
        private static bool _skipping;

        // 当前行正文：Append 时累积成整句（重读不会只念半句）。
        // 说话人前缀按配置在播报时拼，不存进缓冲，改配置后立刻生效。
        private static string _line = "";
        private static string _speaker = "";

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
                // 辅助打印机（PopupMessage 悬停气泡、EyeMessage* 眼窗线索）不覆盖主剧情台词，
                // 也不打断正在朗读的长段独白（其文本分别由 HoverText / InWorld 负责读取）。
                string printerId = args.Printer != null ? args.Printer.Id : "";
                if (GameLogic.IsAuxPrinter(printerId)) return;

                string raw = args.Message.Text;   // LocalizableText → string 隐式转换
                string text = TextProc.Clean(raw);
                if (!TextProc.ShouldRead(text)) return;

                // Append：往同一行追加（本作存在 MaxRevealDelay / SetRevealSpeed
                // 命令，逐字显示可能拆多段）——累积成整句，重读不会只念半句。
                bool isAppend = args.Append;
                if (isAppend) _line += text;
                else _line = text;

                // 说话人：本作作者标签是普通文字；Label 空则用 Id
                _speaker = "";
                if (args.Message.Author.HasValue)
                {
                    var a = args.Message.Author.Value;
                    string label = a.Label;
                    _speaker = TextProc.Speaker(string.IsNullOrWhiteSpace(label) ? a.Id : label);
                }

                string line = Compose();

                // 快进期间只记不念（否则刷屏），停快进时由 OnSkip(false) 补念。
                // 关掉「朗读剧情台词」时同理：不自动念，但必须能被重读键翻回来。
                if (_skipping || !ReadLinesEnabled())
                {
                    Repeat.Note(line);
                    return;
                }

                if (isAppend)
                {
                    // 追加段：使用 interrupt=false 接续排队，绝不掐断前半句未读完的语音；
                    // 整句另记进缓冲区，重读键听到的是完整一句。
                    SpeechQueue.SayLong(text, false);
                    Repeat.Note(line);
                }
                else
                {
                    SpeechQueue.SayLong(line, true);
                }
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
            if (!announce || string.IsNullOrEmpty(_line) || !ReadLinesEnabled()) return;
            SpeechQueue.SayLong(Compose(), true);
        }

        /// <summary>
        /// 按「朗读时带上说话人」配置拼前缀。旁白没有作者，不加前缀。
        /// v0.1.0.2 之前这里是无条件拼接，配置项等于死配置（审计发现）。
        /// </summary>
        private static string Compose()
        {
            if (string.IsNullOrEmpty(_line)) return "";
            bool withName = Plugin.CfgSpeakName == null || Plugin.CfgSpeakName.Value;
            if (!withName || string.IsNullOrEmpty(_speaker)) return _line;
            return _speaker + "：" + _line;
        }

        private static bool ReadLinesEnabled()
        {
            return Plugin.CfgReadLines == null || Plugin.CfgReadLines.Value;
        }
    }
}
