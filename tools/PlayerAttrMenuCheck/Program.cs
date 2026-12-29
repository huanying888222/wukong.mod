using WkAccess.A11y;
using WkAccess.BM.UI;

// 直接编译生产菜单。替身仅提供披挂界面和余额，没有战斗角色、属性计算或读屏依赖。
int checks = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name + "，实际播报 " + A11yTolk.Last);
    checks++;
}
void Toggle()
{
    WkAccess.BM.UI.Environment.TickCount += 301;
    PlayerAttrMenu.Toggle();
}
void Scroll(int count, string expected)
{
    for (int i = 0; i < count; i++) PlayerAttrMenu.OnDown();
    Check(A11yTolk.Last == expected, expected);
}

var panel = new Panel();
GSG.UIMgr.Page = new UIEquipMain(panel);
GameState.IsEquipPageShowing = false;
Toggle();
Check(!PlayerAttrMenu.IsOpen && UTextBlock.Reads == 0, "离开披挂页");
GameState.IsEquipPageShowing = true;
Toggle();
Check(A11yTolk.Last == "玩家属性，共19项，灵蕴：300", "开场");
Check(UTextBlock.Reads == 17, "只读等级、两项经验和十四行主数字各一次");
PlayerAttrMenu.Toggle();
Check(PlayerAttrMenu.IsOpen, "防抖");
panel.SetAttack("188");
string[] expected = { "等级，81", "经验，73，总100", "基础属性", "生命，600", "法力，240",
    "气力，180", "攻击，120", "防御，231", "气力恢复，8", "暴击率，0%", "暴击伤害，162%",
    "伤害加成，7%", "伤害减免，80%", "四灾耐性", "寒冻耐性，-3", "火焚耐性，1",
    "毒伤耐性，0", "雷蛰耐性，4", "灵蕴：300" };
foreach (var line in expected) Scroll(1, line);
PlayerAttrMenu.OnUp();
Check(A11yTolk.Last == "雷蛰耐性，4", "上翻循环");
Check(UTextBlock.Reads == 17 && GSG.GamePlayer.Reads == 1, "翻阅不取新值");
Toggle();
Check(!PlayerAttrMenu.IsOpen && A11yTolk.Last == "已关闭", "手动关闭");
Toggle();
Scroll(7, "攻击，188");
PlayerAttrMenu.Close();
PlayerAttrMenu.OnDown();
Check(!PlayerAttrMenu.IsOpen && A11yTolk.Last == "攻击，188", "自动关闭后不响应旧输入");
panel.Expand();
Toggle();
Scroll(1, "等级，82");
Scroll(6, "攻击，200");
PlayerAttrMenu.Close();
panel.SetAttack("Text Block");
Toggle();
Scroll(7, "攻击，无法读取");
Scroll(1, "防御，231");
PlayerAttrMenu.Close();
GSG.UIMgr.Page = new UIWeaponBuild(new Panel(), false);
Toggle();
Check(!PlayerAttrMenu.IsOpen, "排除铸造");
GSG.UIMgr.Page = new UIWeaponBuild(new Panel(), true);
Toggle();
Scroll(7, "攻击，120");
PlayerAttrMenu.Close();
GSG.UIMgr.Page = new UIEquipMain(null);
Toggle();
Check(!PlayerAttrMenu.IsOpen && A11yTolk.Last == "玩家属性，无法读取", "面板未就绪不沿用旧值");
Console.WriteLine($"PASS {checks}");

namespace WkAccess.BM.UI { static class Environment { public static int TickCount; } }
namespace WkAccess.A11y
{
    static class A11yLog
    {
        public static void Info(string message) { }
        public static void Warning(string message) { }
        public static void Error(string message) => throw new Exception(message);
    }
    static class A11yTolk
    {
        public static string Last = "";
        public static void Speak(string text, bool interrupt) => Last = text;
    }
}
namespace ResB1 { enum MoneyType { Spirit } }
enum ERoleUIType { Equip }
static class BagTabAnnouncer { public static ERoleUIType CurrentTabType => ERoleUIType.Equip; }
static class GameState { public static bool IsEquipPageShowing; }
static class GSG
{
    public static readonly Manager UIMgr = new();
    public static readonly Player GamePlayer = new();
}
class Manager { public object? Page; public object? GetStackTopUIPage() => Page; }
class Player
{
    public int Reads;
    public Player BagHelper => this;
    public long GetBagMoneyNum(ResB1.MoneyType type) { Reads++; return 300; }
}
class UIEquipMain(Panel? panel) { readonly Panel? RoleAttr = panel; }
class DSWeaponBuild(bool role) { public readonly bool IsInRole = role; }
class UIWeaponBuild(Panel panel, bool role)
{
    readonly DSWeaponBuild DataStore = new(role);
    readonly Panel RoleAttr = panel;
}
class UTextBlock(string value)
{
    public static int Reads;
    public bool IsDestroyed => false;
    public bool IsValidLowLevel() => true;
    public string GetText() { Reads++; return value; }
}
enum EBGUAttrFloat { HpMax, MpMax, StaminaMax, Atk, Def, StaminaRecover, CritRate,
    CritMultiplier, DmgAddition, DmgDef, FreezeDef, BurnDef, PoisonDef, ThunderDef }
record Prop<T>(T Value);
record DSAttr(Prop<EBGUAttrFloat> EffectAttrType);
class DSRoleMain { public Prop<bool> ShowComplexAttr = new(false); }
static class DSRoleAttrV2
{
    public static bool IsOnlyShowComplexAttr(EBGUAttrFloat key) => key >= EBGUAttrFloat.FreezeDef;
}
class VIAttrV2(string value)
{
    readonly UTextBlock TxtOtherNum = new(value);
    readonly UTextBlock TxtOtherChange = new("+999");
}
class Panel
{
    readonly DSRoleMain RoleMainDStore = new();
    readonly UTextBlock TxtLevel = new("81"), TxtLevelUnfold = new("82"),
        TxtExpNow = new("73"), TxtExpTotal = new("100");
    readonly Dictionary<DSAttr, VIAttrV2> RoleAttrDic = new(), RoleAttrComplexDic = new();
    public Panel()
    {
        string[] values = { "600", "240", "180", "120", "231", "8", "0%", "162%", "7%", "80%", "-3", "1", "0", "4" };
        foreach (var key in Enum.GetValues<EBGUAttrFloat>().Reverse())
        {
            var attr = new DSAttr(new(key));
            RoleAttrComplexDic[attr] = new(values[(int)key]);
            if (!DSRoleAttrV2.IsOnlyShowComplexAttr(key)) RoleAttrDic[attr] = new(values[(int)key]);
        }
        RoleAttrComplexDic[new(new(EBGUAttrFloat.Atk))] = new("200");
    }
    public void Expand() => RoleMainDStore.ShowComplexAttr = new(true);
    public void SetAttack(string value)
        => (RoleMainDStore.ShowComplexAttr.Value ? RoleAttrComplexDic : RoleAttrDic)[new(new(EBGUAttrFloat.Atk))] = new(value);
}
