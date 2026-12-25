using System;

namespace SisterOtherParanoiaA11y.Tests
{
    /// <summary>
    /// 逐作层纯逻辑测试（GameLogic）：
    ///   · 场景热点中文映射（HotspotLabelOf）
    ///   · 世界窗口九宫格方位（PositionHint）
    ///   · 眼窗同级打印机 ID 解析（ExtractPrinterId）
    ///   · 交互界面提示语（DescribeShowUi）
    ///   · 编号型热点去重命名（NumberedHotspotLabel，Object2 vs Object2 (1)）
    /// </summary>
    internal static class GameLogicTests
    {
        public static void Run()
        {
            Harness.Group("GameLogic.HotspotLabelOf：场景热点中文映射");
            Harness.Eq("Bad_Person1 → 老人", "老人", GameLogic.HotspotLabelOf("Bad_Person1"));
            Harness.Eq("Bad_Person2 → 女高中生", "女高中生", GameLogic.HotspotLabelOf("Bad_Person2"));
            Harness.Eq("Bad_Person3 → 上班族", "上班族", GameLogic.HotspotLabelOf("Bad_Person3"));
            Harness.Eq("Bad_Person4 → 小孩", "小孩", GameLogic.HotspotLabelOf("Bad_Person4"));
            Harness.Eq("Dinner → 晚餐", "晚餐", GameLogic.HotspotLabelOf("Dinner"));
            Harness.Eq("Cocoon → 茧", "茧", GameLogic.HotspotLabelOf("Cocoon"));
            Harness.Eq("Door → 门", "门", GameLogic.HotspotLabelOf("Door"));
            Harness.Eq("大小写不敏感", "茧", GameLogic.HotspotLabelOf("cocoon"));
            Harness.Eq("未知 id 原样返回", "e2e_probe", GameLogic.HotspotLabelOf("e2e_probe"));
            Harness.Eq("空串兜底", "热点", GameLogic.HotspotLabelOf("  "));

            Harness.Group("GameLogic.PositionHint：屏幕九宫格方位");
            Harness.Eq("左上", "左上方", GameLogic.PositionHint(0.1f, 0.9f));
            Harness.Eq("中上", "上方", GameLogic.PositionHint(0.5f, 0.9f));
            Harness.Eq("右上", "右上方", GameLogic.PositionHint(0.9f, 0.9f));
            Harness.Eq("左侧", "左侧", GameLogic.PositionHint(0.1f, 0.5f));
            Harness.Eq("中央", "中央", GameLogic.PositionHint(0.5f, 0.5f));
            Harness.Eq("右侧", "右侧", GameLogic.PositionHint(0.9f, 0.5f));
            Harness.Eq("左下", "左下方", GameLogic.PositionHint(0.1f, 0.1f));
            Harness.Eq("中下", "下方", GameLogic.PositionHint(0.5f, 0.1f));
            Harness.Eq("右下", "右下方", GameLogic.PositionHint(0.9f, 0.1f));

            Harness.Group("GameLogic.ExtractPrinterId：眼窗同级打印机解析");
            Harness.Eq("标准 @printer 语句", "EyeMessage2",
                GameLogic.ExtractPrinterId("@printer EyeMessage2 appearance:Window position:5.94,0.26,0.00 !hideOther"));
            Harness.Eq("多空格容错", "EyeMessage1",
                GameLogic.ExtractPrinterId("@printer   EyeMessage1\n@wait 0.1"));
            Harness.Eq("大小写不敏感", "EyeMessage5",
                GameLogic.ExtractPrinterId("@PRINTER EyeMessage5"));
            Harness.Eq("无 @printer 返回空", "", GameLogic.ExtractPrinterId("@sfx click"));
            Harness.Eq("null 安全", "", GameLogic.ExtractPrinterId(null));

            Harness.Group("GameLogic.DescribeShowUi：交互界面提示");
            Harness.Eq("SpiderUI 提示", "蜘蛛网，选择章节节点", GameLogic.DescribeShowUi("SpiderUI"));
            Harness.Eq("OP_Store 提示", "商店调查画面", GameLogic.DescribeShowUi("OP_Store"));
            Harness.Eq("SmartPhone 提示", "手机调查画面", GameLogic.DescribeShowUi("SmartPhone"));
            Harness.Eq("Sister_CG1_SearchBad 提示", "画面调查", GameLogic.DescribeShowUi("Sister_CG1_SearchBad"));
            Harness.Contains("HiyakawaInputUI 含输入框指引", "输入框", GameLogic.DescribeShowUi("HiyakawaInputUI"));
            Harness.Eq("非交互界面返回空", "", GameLogic.DescribeShowUi("TitleUI"));
            Harness.Eq("null 返回空", "", GameLogic.DescribeShowUi(null));

            Harness.Group("GameLogic.NumberedHotspotLabel：编号热点与克隆后缀去重");
            Harness.Eq("Object1", "画面热点 1", GameLogic.NumberedHotspotLabel("Object1"));
            Harness.Eq("Object2 与 Object2 (1) 区分开", "画面热点 2 之 2", GameLogic.NumberedHotspotLabel("Object2 (1)"));
            Harness.Eq("Object4 (1)", "画面热点 4 之 2", GameLogic.NumberedHotspotLabel("Object4 (1)"));
            Harness.Eq("Person3", "地图人物 3", GameLogic.NumberedHotspotLabel("Person3"));
            Harness.Eq("mobm1", "男性路人 1", GameLogic.NumberedHotspotLabel("mobm1"));
            Harness.Eq("mobg2", "女性路人 2", GameLogic.NumberedHotspotLabel("mobg2"));
            Harness.Eq("非编号名返回空", "", GameLogic.NumberedHotspotLabel("NewGameButton"));
        }
    }
}
