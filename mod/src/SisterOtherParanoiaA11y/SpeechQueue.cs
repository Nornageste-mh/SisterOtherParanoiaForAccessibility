using System.Collections.Generic;

namespace SisterOtherParanoiaA11y
{
    /// <summary>
    /// 长文本分段排队播报助手（L3，严格只走 L1 Repeat 唯一出口，不直接调用 Speech.Speak）。
    ///
    /// 解决争渡 ZDSRAPI / 部分 TTS 合成器在单次超长文本（例如本作 Opening / Ending 的
    /// 466 字独白，或英文本地化 600+ 字符长段）中出现尾部截断的问题：
    ///   · 短文本（≤ 140 字符）：直接 Repeat.Say(text, interrupt)
    ///   · 长文本：按自然句界分段，首段按 interrupt 播报，后续各段以 interrupt=false 顺序排队，
    ///     最后用 Repeat.Note(fullText) 把完整原文写回重读缓冲区，保证退格重读也是完整内容。
    /// </summary>
    internal static class SpeechQueue
    {
        internal const int DefaultMaxChunkLength = 140;

        public static void SayLong(string fullText, bool interrupt = true)
        {
            if (string.IsNullOrEmpty(fullText)) return;
            List<string> chunks = GameLogic.SplitSpeechChunks(fullText, DefaultMaxChunkLength);
            if (chunks.Count <= 1)
            {
                Repeat.Say(fullText, interrupt);
                return;
            }
            for (int i = 0; i < chunks.Count; i++)
            {
                Repeat.Say(chunks[i], i == 0 && interrupt);
            }
            // 把完整整句写回缓冲区顶部，避免重读只读最后一段
            Repeat.Note(fullText);
        }

        /// <summary>重读当前缓冲区内容：若超过单段阈值则同样分段排队，避免重读长句被截断。</summary>
        public static void ReplayCurrent()
        {
            string cur = Repeat.Current;
            if (string.IsNullOrEmpty(cur) || cur.Length <= DefaultMaxChunkLength)
            {
                Repeat.Again();
                return;
            }
            List<string> chunks = GameLogic.SplitSpeechChunks(cur, DefaultMaxChunkLength);
            for (int i = 0; i < chunks.Count; i++)
            {
                Repeat.Say(chunks[i], i == 0);
            }
            Repeat.Note(cur);
        }
    }
}
