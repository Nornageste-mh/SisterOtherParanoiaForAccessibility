using UnityEngine;

namespace SisterOtherParanoiaA11y.Tests
{
    /// <summary>
    /// Hotkey.Parse（按键描述解析）用例。
    ///
    /// 注意边界：KeyCode 用的是 Stubs/UnityStubs.cs 里的测试子集，
    /// 所以这里断言的是**解析规则**（修饰键、多主键、纯数字、往返校验），
    /// 不是「Unity 里存在这个键」。
    /// </summary>
    internal static class HotkeyTests
    {
        internal static void Run()
        {
            Harness.Group("Hotkey.Parse：合法写法");
            AssertOk("F9", KeyCode.F9, false, false, false);
            AssertOk("小写 f9 大小写不敏感", KeyCode.F9, false, false, false, "f9");
            AssertOk("Ctrl+Alt+Shift+R", KeyCode.R, true, true, true, "Ctrl+Alt+Shift+R");
            AssertOk("修饰键大小写与空格不敏感", KeyCode.F9, true, false, true, "alt + shift + f9");
            AssertOk("LeftAlt 按 Alt 处理", KeyCode.F9, true, false, false, "LeftAlt+F9");
            AssertOk("左右修饰键都能用", KeyCode.PageDown, false, true, true, "LeftCtrl+RightShift+PageDown");
            AssertOk("默认重读键 Backspace", KeyCode.Backspace, false, false, false);
            AssertOk("Alpha1 是合法数字键写法", KeyCode.Alpha1, false, false, false);
            AssertOk("多余的 + 被忽略", KeyCode.F9, false, true, false, "Ctrl++F9");
            AssertOk("首尾空格被忽略", KeyCode.F9, false, false, false, "  F9  ");

            Harness.Group("Hotkey.Parse：非法写法必须给人话原因");
            AssertFail("空串", "", "留空");
            AssertFail("null", null, "留空");
            AssertFail("纯空白", "   ", "留空");
            AssertFail("只有修饰键", "Ctrl+Shift", "没有主键");
            AssertFail("单个数字 0", "0", "纯数字");
            AssertFail("多个数字", "12", "纯数字");
            AssertFail("两个主键", "F9+R", "多个主键");
            AssertFail("Unity 不认识的键名", "NotAKey", "不认识");
        }

        private static void AssertOk(string label, KeyCode expectedKey,
            bool alt, bool ctrl, bool shift, string spec = null)
        {
            Hotkey.Spec parsed;
            string why;
            bool ok = Hotkey.Parse(spec ?? expectedKey.ToString(), out parsed, out why);
            Harness.True(label + " 能解析", ok);
            if (!ok)
            {
                System.Console.WriteLine("    （Parse 返回 false，原因：" + why + "）");
                return;
            }
            Harness.Eq(label + " 主键正确", expectedKey, parsed.Key);
            Harness.Eq(label + " Alt", alt, parsed.Alt);
            Harness.Eq(label + " Ctrl", ctrl, parsed.Ctrl);
            Harness.Eq(label + " Shift", shift, parsed.Shift);
            Harness.Eq(label + " 成功时无失败原因", "", why);
        }

        private static void AssertFail(string label, string spec, string whyFragment)
        {
            Hotkey.Spec parsed;
            string why;
            bool ok = Hotkey.Parse(spec, out parsed, out why);
            Harness.False(label + " 应解析失败", ok);
            Harness.Contains(label + " 给出人话原因", whyFragment, why);
        }
    }
}
