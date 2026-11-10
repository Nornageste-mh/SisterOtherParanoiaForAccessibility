namespace SisterOtherParanoiaA11y.Tests
{
    /// <summary>
    /// Repeat（L1 重读缓冲区）语义用例。
    ///
    /// 重点验证两条「踩过两次的坑」：
    ///   · 选项这类临时内容要能被重读（Push 后 Current 指向它）；
    ///   · 选项消失后要能失效、退回台词（Drop 按 tag 生效）。
    /// 说明：history 是私有实现，测试只通过公开的 Current / HasPriority / Again 观察行为，
    /// 不为了测试给冻结层开新口子。
    /// </summary>
    internal static class RepeatTests
    {
        internal static void Run()
        {
            Harness.Group("Repeat：空缓冲区");
            Repeat.Clear();
            Speech.Reset();
            Harness.False("空缓冲区 Again 返回 false", Repeat.Again());
            Harness.Eq("空缓冲区如实说明", "还没有可以重读的内容。", Speech.LastText);
            Harness.True("空缓冲区提示要立即打断", Speech.LastInterrupt);

            Harness.Group("Repeat：Say / Note / Current");
            Repeat.Clear();
            Speech.Reset();
            Repeat.Say("第一句");
            Harness.Eq("Say 会播报", "第一句", Speech.LastText);
            Harness.True("Say 默认打断", Speech.LastInterrupt);
            Harness.Eq("Say 进入缓冲区", "第一句", Repeat.Current);

            Speech.Reset();
            Repeat.Note("第二句");
            Harness.Eq("Note 不播报", 0, Speech.Calls.Count);
            Harness.Eq("Note 也进入缓冲区（只记不念）", "第二句", Repeat.Current);

            Repeat.Say("第三句", false);
            Harness.False("Say 可以要求不打断", Speech.LastInterrupt);
            Harness.Eq("不打断也更新缓冲区", "第三句", Repeat.Current);

            Harness.Group("Repeat：Again 重读当前内容");
            Speech.Reset();
            Harness.True("有内容时 Again 返回 true", Repeat.Again());
            Harness.Eq("Again 念的是缓冲区当前内容", "第三句", Speech.LastText);
            Harness.True("重读要打断（玩家主动请求）", Speech.LastInterrupt);

            Harness.Group("Repeat：Push / Drop 临时优先项");
            Repeat.Clear();
            Speech.Reset();
            Repeat.Note("台词一");
            Repeat.Push("选项：甲、乙", "choices", true);
            Harness.True("Push 后 HasPriority", Repeat.HasPriority);
            Harness.Eq("Push 后重读优先指向选项", "选项：甲、乙", Repeat.Current);
            Harness.Eq("Push 也会播报", "选项：甲、乙", Speech.LastText);

            Repeat.Note("台词二");
            Harness.Eq("有新台词时优先项仍压过它", "选项：甲、乙", Repeat.Current);

            Repeat.Drop("other");
            Harness.True("Drop 的 tag 不匹配时不动", Repeat.HasPriority);

            Repeat.Drop("choices");
            Harness.False("Drop 匹配后清掉优先项", Repeat.HasPriority);
            Harness.Eq("Drop 后退回最近台词", "台词二", Repeat.Current);

            Repeat.Drop("choices");
            Harness.False("重复 Drop 不抛异常，仍无优先项", Repeat.HasPriority);

            Harness.Group("Repeat：选项选中后退回「已选择」");
            // 复刻 Choices.HandleDigit 的真实顺序：Say(已选择) → Clear() 里的 Drop。
            // 这一步保证玩家选中后按重读键听到「已选择：X」，而不是已经消失的选项列表。
            Repeat.Clear();
            Speech.Reset();
            Repeat.Say("台词");
            Repeat.Push("选项：甲、乙", "choices", true);
            Repeat.Say("已选择：甲", true);
            Repeat.Drop("choices");
            Harness.False("选中并清空选项后不再有优先项", Repeat.HasPriority);
            Harness.Eq("重读回到选中播报", "已选择：甲", Repeat.Current);

            Harness.Group("Repeat：Clear 全部清空");
            Repeat.Clear();
            Harness.False("Clear 后无优先项", Repeat.HasPriority);
            Harness.Eq("Clear 后 Current 为空", "", Repeat.Current);
            Harness.False("Clear 后 Again 返回 false", Repeat.Again());
        }
    }
}
