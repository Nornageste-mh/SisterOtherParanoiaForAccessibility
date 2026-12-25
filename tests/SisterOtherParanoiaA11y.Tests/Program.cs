using System;

namespace SisterOtherParanoiaA11y.Tests
{
    /// <summary>
    /// 无头测试入口：`dotnet run --project tests/SisterOtherParanoiaA11y.Tests`
    ///
    /// 全程不发声音、不启动游戏、不连 NVDA（Speech 用桩），因此可以在读屏软件
    /// 正常工作的机器上跑，不抢焦点。
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            Console.WriteLine("妹妹、他人、妄想症 A11y · 无头单元测试");
            Console.WriteLine("（纯逻辑：TextProc / Repeat / Hotkey；不启动游戏、不启动 NVDA）");

            TextProcTests.Run();
            RepeatTests.Run();
            HotkeyTests.Run();
            GameLogicTests.Run();

            return Harness.Summary();
        }
    }
}
