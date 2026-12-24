using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static void CheckPopupOutput(params string[] lines)
    {
        NeedDeliveries(lines);
        NeedPopupEvents(lines);
        NeedRoutes(lines.Select(s => ("GeneralPopup", s)).ToArray());
        NeedTolkReceives(lines);
        var kept = lines.Where((s, i) => i == 0 || s != lines[i - 1]).ToArray();
        NeedHistory(lines.Length, kept.Length);
        Need(TextsOf("history-call").SequenceEqual(lines) && TextsOf("history-add").SequenceEqual(kept),
             "复查文本或顺序不一致");
    }

    class PrivateBase : GSUIPage
    {
        readonly UTextBlock TxtInputGuide = new DemoText { Text = "失效私有按键", Valid = false };
        readonly string TxtTitle = "标题正文";
    }
    sealed class PrivatePage : PrivateBase { }
    sealed class ItemNumber { public int ItemId; }

    static void CheckPopupDetails(int id)
    {
        UseTolk();
        SetupBasic();
        Input(Cases.Single(c => c.Id == id).Title);
        var p = new DemoPage { TxtContent = "继续" };
        var card = new UIDropSpecial();
        var view = card.DropSpecial;
        view.CurItemID = 1001;
        void Refresh() => PopupSpeaker.NotifyPageContentReady();
        void Bind(string name, string type, string detail)
        {
            view.TxtName = name;
            view.TxtType = type;
            view.TxtDetail = detail;
            Refresh();
        }
        switch (id)
        {
            case 2201:
                Expect("只读继续、返回，临时占位和无关关闭不重置");
                ShowActivated(p, EnPageID.SimpleTips);
                PopupSpeaker.NotifyPageClosed(EnPageID.Award);
                PopupSpeaker.NotifyPageActivated(EnPageID.SimpleTips);
                p.TxtContent = "引导文本本本本";
                Refresh();
                p.TxtContent = "继续";
                Refresh();
                p.TxtContent = "返回";
                Refresh();
                CheckPopupOutput("继续", "返回");
                break;
            case 2202:
                Expect("通知关闭后，即使列表尚未更新也不念残留，重开同文再念一次");
                ShowActivated(p, EnPageID.SimpleTips);
                PopupSpeaker.NotifyPageClosed(EnPageID.SimpleTips);
                p.TxtContent = "关闭残留";
                Refresh();
                CheckPopupOutput("继续");
                p.TxtContent = "继续";
                PopupSpeaker.NotifyPageActivated(EnPageID.SimpleTips);
                Refresh();
                CheckPopupOutput("继续", "继续");
                break;
            case 2203:
                Expect("新实例即使同号同文也念一次");
                ShowActivated(p, EnPageID.SimpleTips);
                GSG.UIMgr!.Close(p);
                ShowActivated(new DemoPage { TxtContent = "继续" }, EnPageID.SimpleTips);
                CheckPopupOutput("继续", "继续");
                break;
            case 2204:
                Expect("保留不可点击的可见控件，可见性读取异常时兼容原行为");
                var key = new DemoText { Text = "甲", Mode = ESlateVisibility.HitTestInvisible };
                p.TxtInputGuide = key;
                ShowActivated(p, EnPageID.SimpleTips);
                key.Mode = ESlateVisibility.SelfHitTestInvisible;
                key.Text = "乙";
                Refresh();
                key.VisibilityError = true;
                key.Text = "丙";
                Refresh();
                CheckPopupOutput("继续。甲", "继续。乙", "继续。丙");
                break;
            case 2205:
                Expect("控件树只读可见兄弟，不访问隐藏或无效控件文字");
                var item = new TreeUserWidget();
                var hidden = new DemoText { Text = "旧子项" };
                var invalid = new DemoText { Text = "失效", Valid = false };
                WidgetTreeDumper.RegisterRoot(item, new TreePanel { Children = {
                    new TreePanel { Mode = ESlateVisibility.Collapsed, Children = { hidden } },
                    invalid, new DemoText { Text = "可见" }
                } });
                ShowActivated(new UIGuideNormal { GuideItemRef = item }, EnPageID.GuideNormal);
                CheckPopupOutput("可见");
                Need(hidden.Reads + invalid.Reads == 0, "不应读取隐藏或失效文字");
                break;
            case 2206:
                Expect("不进入隐藏条目，字典只读可见项");
                var old = new TreeUserWidget { Mode = ESlateVisibility.Hidden };
                WidgetTreeDumper.RegisterRoot(old, new TreePanel { Children = { new DemoText { Text = "旧正文" } } });
                ShowActivated(new UIGuideNormal { GuideItemRef = old, GuideItemDic = new Dictionary<int, UWidget> {
                    [1] = old, [2] = new DemoText { Mode = ESlateVisibility.Hidden, Text = "隐藏" },
                    [3] = new DemoText { Text = "显示" }
                } }, EnPageID.GuideNormal);
                CheckPopupOutput("显示");
                break;
            case 2207:
                Expect("反射读取视图字符串，失效或折叠的说明控件不取文字");
                view.TxtName = "灵蕴";
                var detail = new DemoText { Text = "旧说明", Valid = false };
                view.TxtDetail = detail;
                view.TxtType = new DemoText { Text = "旧类型", Mode = ESlateVisibility.Collapsed };
                ShowActivated(card, EnPageID.DropSpecial);
                CheckPopupOutput("灵蕴");
                Need(detail.Reads == 0, "失效说明不得调用GetText");
                break;
            case 2208:
                Expect("父面板折叠时不读字段，恢复可见后读取一次");
                var panel = new TreePanel { Mode = ESlateVisibility.Collapsed };
                var button = new DemoText { Text = "确认", Parent = panel };
                p.TxtInputGuide = button;
                ShowActivated(p, EnPageID.SimpleTips);
                CheckPopupOutput("继续");
                Need(button.Reads == 0, "隐藏面板的字段不应取文字");
                panel.Mode = ESlateVisibility.Visible;
                Refresh();
                Refresh();
                CheckPopupOutput("继续", "继续。确认");
                break;
            case 2209:
                Expect("没有卡片时也及时读编号和数量，次数随数量变化");
                view.CurItemNum = 3;
                ShowActivated(card, EnPageID.DropSpecial);
                CheckPopupOutput("获得灵蕴×3");
                Refresh();
                view.CurItemNum = 4;
                Refresh();
                CheckPopupOutput("获得灵蕴×3", "获得灵蕴×4");
                break;
            case 2210:
                Expect("先报数量，补名称不重复，分批补齐只念新增信息");
                view.CurItemNum = 3;
                ShowActivated(card, EnPageID.DropSpecial);
                Bind("灵蕴", "类型", "");
                CheckPopupOutput("获得灵蕴×3");
                Bind("灵蕴", "材料", "");
                Bind("灵蕴", "材料", "可供使用");
                Refresh();
                CheckPopupOutput("获得灵蕴×3", "材料", "可供使用");
                break;
            case 2211:
                Expect("名称不完全相同时不能截掉前缀，关页后也不沿用旧卡片");
                ShowActivated(card, EnPageID.DropSpecial);
                Bind("灵蕴袋", "材料", "可供使用");
                GSG.UIMgr!.Close(card);
                PopupSpeaker.NotifyPageClosed(EnPageID.DropSpecial);
                view.TxtName = "灵蕴";
                ShowActivated(card, EnPageID.DropSpecial);
                CheckPopupOutput("获得灵蕴", "灵蕴袋。材料。可供使用", "灵蕴。材料。可供使用");
                break;
            case 2212:
                Expect("换物品时，即使类型说明相同也不能丢失新物品名");
                ShowActivated(card, EnPageID.DropSpecial);
                Bind("灵蕴", "材料", "可供使用");
                view.CurItemID = 3001;
                Bind("龙胆", "材料", "可供使用");
                CheckPopupOutput("获得灵蕴", "材料。可供使用", "龙胆。材料。可供使用");
                break;
            case 2213:
                Expect("包装字典只念可见文字，基类私有失效按键跳过");
                ShowActivated(new UIGuideNormal { GuideItemDic = new { Values = new UWidget[] {
                    new DemoText { Text = "隐藏", Mode = ESlateVisibility.Hidden }, new DemoText { Text = "引导" }
                } } }, EnPageID.GuideNormal);
                ShowActivated(new PrivatePage(), EnPageID.NewGamePlusGuide);
                CheckPopupOutput("引导", "标题正文");
                break;
            case 2214:
                Expect("绑定后短暂读回占位不再重复获得提示或说明");
                ShowActivated(card, EnPageID.DropSpecial);
                Bind("灵蕴", "材料", "可供使用");
                Bind("名字名字", "类型", "上次说明");
                Bind("灵蕴", "材料", "可供使用");
                CheckPopupOutput("获得灵蕴", "材料。可供使用");
                break;
            case 2215:
                Expect("编号列表和当前物品都有信息时保留其他物品和准确数量，同一物品只报一次");
                card.SpecialItemList.Add(new ItemNumber { ItemId = 3001 });
                card.SpecialItemList.Add(new ItemNumber { ItemId = 1001 });
                view.CurItemNum = 3;
                ShowActivated(card, EnPageID.DropSpecial);
                Bind("灵蕴", "材料", "可供使用");
                CheckPopupOutput("获得龙胆。获得灵蕴×3", "材料。可供使用");
                break;
            case 2216:
                Expect("静音时首句仅留复查，解静音不补播，后到的卡片需完整朗读");
                A11yTolk.Suppressed = true;
                ShowActivated(card, EnPageID.DropSpecial);
                A11yTolk.Suppressed = false;
                Refresh();
                NeedDeliveries();
                Bind("灵蕴", "材料", "可供使用");
                NeedDeliveries("灵蕴。材料。可供使用");
                NeedHistory(2, 2);
                NeedPopupEvents("获得灵蕴", "灵蕴。材料。可供使用");
                NeedRoutes(("GeneralPopup", "获得灵蕴"), ("GeneralPopup", "灵蕴。材料。可供使用"));
                Need(TextsOf("tolk-suppressed").SequenceEqual(new[] { "获得灵蕴" }), "静音记录应精确命中首句");
                break;
            case 2217:
                Expect("卡片已经完整朗读后，短暂占位不降级重报");
                view.TxtName = "灵蕴";
                view.TxtType = "材料";
                view.TxtDetail = "可供使用";
                ShowActivated(card, EnPageID.DropSpecial);
                Bind("名字名字", "类型", "上次说明");
                Bind("灵蕴", "材料", "可供使用");
                CheckPopupOutput("灵蕴。材料。可供使用");
                break;
            case 2218:
                Expect("旧编号提示不影响重新打开的卡片");
                ShowActivated(card, EnPageID.DropSpecial);
                GSG.UIMgr!.Close(card);
                PopupSpeaker.NotifyPageClosed(EnPageID.DropSpecial);
                view.TxtName = "灵蕴";
                view.TxtType = "材料";
                view.TxtDetail = "可供使用";
                ShowActivated(card, EnPageID.DropSpecial);
                CheckPopupOutput("获得灵蕴", "灵蕴。材料。可供使用");
                break;
            case 2219:
                Expect("新编号即使名称相同也完整朗读");
                ShowActivated(card, EnPageID.DropSpecial);
                view.CurItemID = 4001;
                Bind("灵蕴", "材料", "可供使用");
                CheckPopupOutput("获得灵蕴", "灵蕴。材料。可供使用");
                break;
            default: throw new CaseFailure("未知弹窗细节用例");
        }
    }
}
