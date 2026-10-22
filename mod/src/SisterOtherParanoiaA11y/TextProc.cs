using System.Text;
using System.Text.RegularExpressions;

namespace SisterOtherParanoiaA11y
{
    /// <summary>
    /// 文本清洗（逐作层，L3）—— 本作文本形态来自 P0 全库统计（107 个剧本、
    /// 3227 行台词，语料见 docs/无障碍可行性验证.md 的统计口径；语料原文
    /// 因 IP 红线不入库）：
    ///
    ///   · 富文本只有 ruby 注音：&lt;ruby="さはな"&gt;沙華&lt;/ruby&gt;（全库仅 2 处），
    ///     没有颜色 / 字体标签 —— 不像 Belfry 那种 &lt;color&gt; 满天飞的库。
    ///   · 台词里会出现**字面的 \n 两字符**（textMap 存储形态，非真换行）。
    ///   · 开头常用全角空格（U+3000）缩进；ruby 前有全角空格。
    ///   · Naninovel 的 LocalizableText → string 隐式转换拿到的已经是**本地化
    ///     解析后的最终文本**（旧模组 1.2.0 实机验证过这条通路）。
    ///
    /// 与 Belfry 的差异：Belfry 要剥 &lt;color&gt;、转「」；本作只有 ruby，
    /// 清洗目标是「注音保留为读音、字面 \n 变空格、全角空格折叠」。
    /// </summary>
    internal static class TextProc
    {
        // ruby：&lt;ruby="注音"&gt;正文&lt;/ruby&gt; → 正文（注音）
        // 语音合成读「沙華（さはな）」比只读汉字正文更准（合成引擎多半不会读汉字
        // 的正确音读，作者加 ruby 注音就是为了这个）。
        private static readonly Regex RubyRe =
            new Regex("<ruby=\"([^\"]*)\">([^<]*)</ruby>", RegexOptions.Compiled);

        // 兜底：万一后续版本加了其它富文本标签（本作当前全库没有别的标签）
        private static readonly Regex TagRe =
            new Regex("<[^>]+>", RegexOptions.Compiled);

        /// <summary>把一条台词清洗成可直接送进 Speech.Speak 的字符串。</summary>
        public static string Clean(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";

            // 1) ruby → 正文（注音）
            string s = RubyRe.Replace(raw, delegate (Match m)
            {
                string body = m.Groups[2].Value;
                string rt = m.Groups[1].Value;
                return rt.Length > 0 ? body + "（" + rt + "）" : body;
            });

            // 2) 兜底剥其它标签（本作当前为空操作）
            s = TagRe.Replace(s, " ");

            // 3) 字面 \n 两字符、真 \r \n、全角空格 → 单个空格
            s = s.Replace("\\n", " ");
            s = s.Replace('\r', ' ').Replace('\n', ' ');
            s = s.Replace('\u3000', ' ');

            // 4) 折叠连续空格 + Trim
            var sb = new StringBuilder(s.Length);
            bool prevSpace = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool space = c == ' ';
                if (space && prevSpace) continue;
                sb.Append(c);
                prevSpace = space;
            }
            return sb.ToString().Trim();
        }

        /// <summary>说话人名清洗。本作作者标签是普通文字（无括号装饰），
        /// 只做 Trim；空 / 空白返回 ""（旁白，不加前缀）。</summary>
        public static string Speaker(string label)
        {
            return string.IsNullOrWhiteSpace(label) ? "" : label.Trim();
        }

        /// <summary>要不要朗读这一行。</summary>
        public static bool ShouldRead(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            // 纯符号行（「……」「—」「♪」等）不读：没有任何字母 / 数字 / 假名 / 汉字。
            // 汉字、假名在 .NET 里都算 letter，Char.IsLetterOrDigit 全覆盖。
            for (int i = 0; i < text.Length; i++)
                if (char.IsLetterOrDigit(text[i])) return true;
            return false;
        }
    }
}
