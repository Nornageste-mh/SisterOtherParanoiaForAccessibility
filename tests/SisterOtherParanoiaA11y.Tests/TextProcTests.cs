namespace SisterOtherParanoiaA11y.Tests
{
    /// <summary>
    /// TextProc（文本清洗）用例 —— 对应 docs/无障碍可行性验证.md 里统计出的本作文本形态：
    /// 只有 ruby 注音、字面 \n 两字符、全角空格缩进。
    /// </summary>
    internal static class TextProcTests
    {
        internal static void Run()
        {
            Harness.Group("TextProc.Clean：空输入");
            Harness.Eq("null → 空串", "", TextProc.Clean(null));
            Harness.Eq("空串 → 空串", "", TextProc.Clean(""));
            Harness.Eq("纯空白 → 空串（折叠后 Trim）", "", TextProc.Clean("   "));

            Harness.Group("TextProc.Clean：ruby 注音");
            Harness.Eq(
                "ruby 保留读音：正文（注音）",
                "沙華（さはな）",
                TextProc.Clean("<ruby=\"さはな\">沙華</ruby>"));
            Harness.Eq(
                "ruby 注音为空 → 只留正文",
                "沙華",
                TextProc.Clean("<ruby=\"\">沙華</ruby>"));
            Harness.Eq(
                "ruby 与后续文字不粘连",
                "沙華（さはな），你好",
                TextProc.Clean("<ruby=\"さはな\">沙華</ruby>，你好"));

            Harness.Group("TextProc.Clean：换行与空格");
            Harness.Eq(
                "字面 \\n 两字符 → 空格",
                "第一行 第二行",
                TextProc.Clean("第一行\\n第二行"));
            Harness.Eq(
                "真 CRLF → 空格",
                "第一行 第二行",
                TextProc.Clean("第一行\r\n第二行"));
            Harness.Eq(
                "全角空格 U+3000 → 空格并折叠",
                "你好",
                TextProc.Clean("\u3000\u3000你好\u3000"));
            Harness.Eq(
                "连续半角空格折叠为一个",
                "a b",
                TextProc.Clean("a   b"));

            Harness.Group("TextProc.Clean：兜底剥标签");
            Harness.Eq(
                "未知富文本标签被替换为空格",
                "赤 字",
                TextProc.Clean("赤<size=20></size>字"));
            Harness.Eq(
                "标签在行首时 Trim 掉",
                "赤",
                TextProc.Clean("<color=red>赤</color>"));

            Harness.Group("TextProc.Speaker：说话人");
            Harness.Eq("两端空白 Trim", "沙華", TextProc.Speaker("  沙華 "));
            Harness.Eq("null → 空白（旁白无前缀）", "", TextProc.Speaker(null));
            Harness.Eq("空串 → 空白", "", TextProc.Speaker(""));
            Harness.Eq("纯空白 → 空白", "", TextProc.Speaker("   "));
            Harness.Eq("全角空格也 Trim", "沙華", TextProc.Speaker("\u3000沙華\u3000"));

            Harness.Group("TextProc.ShouldRead：纯符号行不读");
            Harness.False("省略号行", TextProc.ShouldRead("……"));
            Harness.False("破折号行", TextProc.ShouldRead("——"));
            Harness.False("音符行", TextProc.ShouldRead("♪"));
            Harness.False("空串", TextProc.ShouldRead(""));
            Harness.False("纯空白", TextProc.ShouldRead("   "));
            Harness.True("汉字行", TextProc.ShouldRead("沙華"));
            Harness.True("假名行", TextProc.ShouldRead("さはな"));
            Harness.True("数字行", TextProc.ShouldRead("123"));
            Harness.True("符号加文字", TextProc.ShouldRead("……啊"));
        }
    }
}
