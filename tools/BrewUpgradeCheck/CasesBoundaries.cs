using WkAccess.A11yMod.Features.Page;
using WkAccess.BM.UI;
namespace BrewUpgradeCheck;

public sealed class SelectionPanel
{
    public GSUIBiProp<object?> InnerActiveItem = new(null);
    public GSUIBiProp<object?> ActiveItem = new(null);
}

public static partial class Program
{
    static string RequestedDetail()
    {
        var text = NpcInteractAnnouncer.GetCurrentDetailText(out var wineSlots);
        return PageBrewingUpgradePolicy.AppendWineSlot(text ?? "", wineSlots);
    }

    static void RegisterTeacherCases()
    {
        const string noCosts = "仙酿甲。上品。此酒醇厚。升级效果，效果一。效果二。泡酒物槽位2，升阶后3";
        void Detail(string id, string title, Action<BrewWorld, UIWineStrength, FakeCostItem> setup, string expected)
        {
            RunCase(id, title, "酒品详情，" + title, () =>
            {
                var (w,p,_,_) = FullWineDetail();
                setup(w, p, p.DataStore.WineDetail!.CostItemList![0]);
                var actual = RequestedDetail();
                Eq(actual, expected);
                return (expected,actual);
            });
        }
        Detail("T01", "隐藏的旧材料行不读", (w,p,c) => c.CanVisable!.Value = false, noCosts);
        Detail("T02", "页面显示问号时不报真名", (w,p,c) => c.IsShowUnkownItem!.Value = false, noCosts);
        Detail("T03", "材料已发现，正常保留数量", (w,p,c) =>
        {
            c.IsShowUnkownItem!.Value = false;
            w.Bag.ItemExists = _ => true;
        }, WineFinal);
        Detail("T04", "行允许展示但实际隐藏", (w,p,c) => c.Visable!.Value = false, noCosts);
        Detail("T05", "保留当前材料，忽略后方已隐藏的复用行", (w,p,c) =>
        {
            w.AddItem(3002,"火铃草");
            p.DataStore.WineDetail!.CostItemList!.Add(Cost(3002,2,1,false,false));
        }, WineFinal);
        Detail("T06", "切至乙，选中事件仍在等待，旧详情不可用", (w,p,c) =>
        {
            p.DataStore.WineItemPanelDS = new SelectionPanel();
            p.DataStore.WineItemPanelDS.InnerActiveItem.Value = new DSRoleWine(5002, 22);
            p.DataStore.WineItemPanelDS.ActiveItem.Value = new DSRoleWine(5001, 11);
        }, "仙酿乙。泡酒物槽位3");
        Detail("T07", "已选乙但面板仍为甲", (w,p,c) =>
        {
            p.DataStore.WineItemPanelDS = new SelectionPanel();
            p.DataStore.WineItemPanelDS.ActiveItem.Value = new DSRoleWine(5002, 22);
        }, "仙酿乙。泡酒物槽位3");
        Detail("T08", "当前酒与面板一致", (w,p,c) =>
        {
            p.DataStore.WineItemPanelDS = new SelectionPanel();
            p.DataStore.WineItemPanelDS.InnerActiveItem.Value = new DSRoleWine(5001,11);
            p.DataStore.WineDetail!.BagWine!.Value = new DSRoleWine(5001,11);
        }, WineFinal);
        Detail("T09", "当前酒和面板编号一致，BagWine 仍为上一瓶", (w,p,c) =>
        {
            p.DataStore.WineItemPanelDS = new SelectionPanel();
            p.DataStore.WineItemPanelDS.InnerActiveItem.Value = new DSRoleWine(5001,11);
            p.DataStore.WineDetail!.BagWine!.Value = new DSRoleWine(5002,22);
        }, "仙酿甲。泡酒物槽位2，升阶后3");
        RunCase("T10","葫芦同编号不同实例","当前 UID 78，旧详情 77",() =>
        {
            var (_,p,_,_) = FullGourdDetail();
            p.DataStore.HuluItemPanelDS = new SelectionPanel();
            p.DataStore.HuluItemPanelDS.InnerActiveItem.Value = new DSRoleEquip(2001,78);
            var actual = RequestedDetail();
            Eq(actual,"老葫芦");
            return ("老葫芦",actual);
        });
        void Focus(string id,string title,Action<BrewWorld,FakeCostItem> setup,string expected)
        {
            RunCase(id,title,"葫芦 UID 77，配置需落伽香藤 3，" + title,() =>
            {
                var w=NewWorld();
                w.AddItem(3001,"落伽香藤");
                w.AddHulu(2001,"老葫芦",2002,(3001,3));
                w.AddHulu(2002,"二阶",0);
                var (p,_,widgets)=HuluCells(w,new DSRoleEquip(2001,77));
                var cost=Cost(3001,3,1,false);
                p.DataStore.GourdDetail=GourdDetail(2001,77,"CostNotEnough",cost);
                w.Bag.HuluByUid = _ => false;
                setup(w,cost);
                var (_,actual)=ExtractAndAppend(widgets[0]);
                Eq(actual,expected);
                return (expected,actual);
            });
        }
        const string cell="老葫芦，1行1格，共4格";
        Focus("T11","持有数未知，仍有不足标志", (w,c) => c.OwnNum=null,cell+"，材料不足");
        Focus("T12","实际隐藏的材料不点名", (w,c) => c.Visable!.Value=false,cell+"，材料不足");
        Focus("T13","背包已无此实例", (w,c) => w.Bag.EquipIds.Clear(),cell);
        Focus("T14","背包实例编号与格子不符", (w,c) => w.Bag.EquipIds[77]=2101,cell);
        Focus("T15","持有数异常为负", (w,c) => c.OwnNum!.Value=-1,cell+"，材料不足");
        Detail("T16","槽位为负时只用可信的下一阶", (w,p,c) => w.GetWine(5001)!.ItemListCount=-1,
               WineOriginal+"。升阶后泡酒物槽位3");
        Detail("T17","材料持有数读取失败", (w,p,c) => c.OwnNum=null, noCosts);
        Detail("T18","编号换新，材料仍为前一件", (w,p,c) =>
        {
            w.AddItem(3002,"火铃草");
            c.ItemId!.Value=3002;
        }, noCosts);
        Detail("T19","选中格为空，不能重复上一瓶酒的详情", (w,p,c) =>
        {
            p.DataStore.WineItemPanelDS = new SelectionPanel();
            p.DataStore.WineItemPanelDS.InnerActiveItem.Value = new DSRoleWine(0,0);
        }, "空");
        Detail("T20","显示真实材料名但持有数为零，保留原有需求数量", (w,p,c) => c.OwnNum!.Value=0,
            WineFinal.Replace("持有1，",""));
        RunCase("T21","焦点接线","检查提取、状态合句、唯一焦点通知的顺序",() =>
        {
            var extractors = ReadProd("BM/UI/B1WidgetExtractors.cs");
            var patch = ReadProd("A11yMod/Patches/BUI_Button.cs");
            var code = System.Text.RegularExpressions.Regex.Replace(patch, @"(?s:/\*.*?\*/)|//[^\r\n]*", "");
            SourceHas(extractors, "Extract_GearItemForge(UUserWidget w) => BrewingForgeCell.Extract(w);", "提取器");
            Require(System.Text.RegularExpressions.Regex.IsMatch(extractors, "register\\(\\\"BI_GearItem_Forge_C\\\",\\s*Extract_GearItemForge\\);"), "升阶格子未注册");
            int a=code.IndexOf("UIScreenTextProvider.Extract(", StringComparison.Ordinal);
            int b=code.IndexOf("text = PageBrewingUpgradePolicy.AppendUpgradeStatus(", StringComparison.Ordinal);
            int c=code.IndexOf("UIFocusTracker.NotifyEnter(gsid, cn, text);", StringComparison.Ordinal);
            Count(code,"UIFocusTracker.NotifyEnter(",1,"唯一的焦点通知");
            Require(a>=0 && a<b && b<c, "提取、合句和通知的顺序不符");
            No(code,"A11yTolk.Speak(","焦点补丁不能另行出声");
            return ("提取→合句→一次通知","提取→合句→一次通知");
        });
    }
}
