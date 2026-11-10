using System;
using System.Collections.Generic;

namespace SisterOtherParanoiaA11y.Tests
{
    /// <summary>
    /// 零依赖断言器。失败不抛异常（一次跑完所有用例），返回非零退出码给 CI / verify.ps1。
    /// </summary>
    internal static class Harness
    {
        private static int _passed;
        private static int _failed;
        private static readonly List<string> _failures = new List<string>();
        private static string _group = "(未分组)";

        internal static void Group(string name)
        {
            _group = name;
            Console.WriteLine();
            Console.WriteLine("[" + name + "]");
        }

        internal static void Eq<T>(string name, T expected, T actual)
        {
            if (EqualityComparer<T>.Default.Equals(expected, actual))
            {
                Pass(name);
                return;
            }
            Fail(name, "期望 <" + Show(expected) + ">，实际 <" + Show(actual) + ">");
        }

        internal static void True(string name, bool condition)
        {
            if (condition) Pass(name);
            else Fail(name, "期望 true，实际 false");
        }

        internal static void False(string name, bool condition)
        {
            if (!condition) Pass(name);
            else Fail(name, "期望 false，实际 true");
        }

        internal static void Contains(string name, string expectedSubstring, string actual)
        {
            if (actual != null && actual.Contains(expectedSubstring))
            {
                Pass(name);
                return;
            }
            Fail(name, "期望包含 <" + expectedSubstring + ">，实际 <" + Show(actual) + ">");
        }

        internal static void NotContains(string name, string unexpectedSubstring, string actual)
        {
            if (actual == null || !actual.Contains(unexpectedSubstring))
            {
                Pass(name);
                return;
            }
            Fail(name, "期望不包含 <" + unexpectedSubstring + ">，实际 <" + Show(actual) + ">");
        }

        /// <summary>打印汇总并返回进程退出码：0 = 全绿。</summary>
        internal static int Summary()
        {
            Console.WriteLine();
            Console.WriteLine("========================================");
            if (_failed == 0)
            {
                Console.WriteLine("通过 " + _passed + " / " + (_passed + _failed) + " 项：全部成功。");
                Console.WriteLine("========================================");
                return 0;
            }

            Console.WriteLine("通过 " + _passed + " / " + (_passed + _failed) + " 项，失败 " + _failed + " 项：");
            foreach (string f in _failures) Console.WriteLine("  [FAIL] " + f);
            Console.WriteLine("========================================");
            return 1;
        }

        private static void Pass(string name)
        {
            _passed++;
            Console.WriteLine("  [ok] " + name);
        }

        private static void Fail(string name, string detail)
        {
            _failed++;
            string line = _group + " · " + name + " —— " + detail;
            _failures.Add(line);
            Console.WriteLine("  [FAIL] " + name + " —— " + detail);
        }

        private static string Show(object value)
        {
            if (value == null) return "<null>";
            string s = value as string;
            if (s == null) return value.ToString();
            // 空白 / 换行可见化，避免「看起来一样却失败」时无从排查。
            return s.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\u3000", "\\u3000");
        }
    }
}
