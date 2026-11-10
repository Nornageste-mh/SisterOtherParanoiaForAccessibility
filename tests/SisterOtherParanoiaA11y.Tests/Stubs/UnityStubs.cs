using System;

// 只为了编译从 mod 源码链接进来的 Hotkey.cs 而存在的最小 Unity 桩。
//
// 为什么要桩：Hotkey.cs 是 L1 冻结层，不允许为了测试改它（流水线规则：平台层
// 一行都不改）。它引用 UnityEngine.Input / KeyCode。这里提供同名类型，
// 让「解析规则」可以在没有 Unity、没有游戏进程的情况下被真实执行。
//
// 边界（必须诚实写在测试 README 里）：
//   · 下面的 KeyCode 成员是**测试自用的子集**，不保证与 Unity 的完整枚举一致；
//     因此这里验证的是 Parse 的**规则**（修饰键、多主键、纯数字、往返校验），
//     而不是「Unity 中有没有这个键」。
//   · Input 一律返回 false —— 测试只覆盖 Parse，不覆盖 Down（边沿检测依赖
//     真实输入系统，属于只能实机验证的部分）。

namespace UnityEngine
{
    /// <summary>Unity KeyCode 的测试子集（仅覆盖 Parse 用例与默认配置用到的键）。</summary>
    internal enum KeyCode
    {
        None = 0,

        Backspace = 8,
        Tab = 9,
        Return = 13,
        Escape = 27,
        Space = 32,
        PageUp = 33,
        PageDown = 34,
        End = 35,
        Home = 36,
        LeftArrow = 37,
        UpArrow = 38,
        RightArrow = 39,
        DownArrow = 40,

        Alpha0 = 48, Alpha1, Alpha2, Alpha3, Alpha4, Alpha5, Alpha6, Alpha7, Alpha8, Alpha9,
        A = 97, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,

        Keypad0 = 256, Keypad1, Keypad2, Keypad3, Keypad4,
        Keypad5, Keypad6, Keypad7, Keypad8, Keypad9,
        KeypadEnter = 271,

        F1 = 282, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,

        LeftShift = 304,
        RightShift = 303,
        LeftControl = 306,
        RightControl = 305,
        LeftAlt = 308,
        RightAlt = 307,
    }

    /// <summary>输入桩：一律「没按」——Parse 不读取输入状态。</summary>
    internal static class Input
    {
        public static bool GetKey(KeyCode key) { return false; }
        public static bool GetKeyDown(KeyCode key) { return false; }
        public static bool GetKeyUp(KeyCode key) { return false; }
    }
}
