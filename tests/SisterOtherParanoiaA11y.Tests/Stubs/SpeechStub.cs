using System;
using System.Collections.Generic;

namespace SisterOtherParanoiaA11y
{
    /// <summary>
    /// Speech 的测试桩：只记录「说了什么、是否打断」，绝不发声。
    ///
    /// 真身 Speech.cs 依赖 NVDA / SAPI / ZDSR 与 Windows 语音 API，
    /// 在测试进程里拉起那些东西会影响正在运行的读屏软件（本任务的红线），
    /// 所以测试工程不编译 Speech.cs，只放这个同名桩。
    /// </summary>
    internal static class Speech
    {
        internal sealed class Call
        {
            public string Text;
            public bool Interrupt;
        }

        private static readonly List<Call> _calls = new List<Call>();

        internal static IReadOnlyList<Call> Calls { get { return _calls; } }

        internal static string LastText
        {
            get { return _calls.Count > 0 ? _calls[_calls.Count - 1].Text : null; }
        }

        internal static bool LastInterrupt
        {
            get { return _calls.Count > 0 && _calls[_calls.Count - 1].Interrupt; }
        }

        public static void Speak(string text, bool interrupt = true)
        {
            _calls.Add(new Call { Text = text, Interrupt = interrupt });
        }

        internal static void Reset()
        {
            _calls.Clear();
        }
    }
}
