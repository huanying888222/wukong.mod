using WkAccess.A11yMod.Features.Page;
using WkAccess.BM.UI;
public sealed class StackStub
{
    public DSBuildEquipItem? Choice;
    public DSBuildEquipItem? GetValue() => Choice;
}
namespace CraftFocusCheck
{
internal static class TeacherCases
{
    static TestCase Test(string id, string title, Action<CheckList,TestWorld> body) =>
        new TestCase { Id=id, Group="事件顺序与边界", Title=title, Body=(c,_)=>{
            using var w=new TestWorld();
            w.AddEquip(100,"甲"); w.AddEquip(200,"乙"); w.Item(201,"旧丝");
            c.Input=title; body(c,w);
        }};
    static void Check(CheckList c, IEnumerable<string> lines, string expected)
    {
        c.Expected=expected; c.Actual=string.Join("|",lines);
        c.Same("准确整句",expected,c.Actual);
    }
    public static IEnumerable<TestCase> Create()
    {
        yield return Test("J01","武器树有自己的选中节点，原列表仍停在甲",(c,w)=>{
            var s=w.Weapon(); s.Built(); s.PageType(1);
            s.Page.ActiveDetailData=new StackStub{Choice=s.Candidate(200)};
            s.Candidate(100); s.ResetSelect(200,0); s.Selection(); s.Finalize();
            Check(c,w.WeaponSaid,"锻造树|乙，可铸造");
        });
        yield return Test("J02","树上光标已到乙，甲的延迟通知不再有效",(c,w)=>{
            var s=w.Weapon(); s.Built(); s.PageType(1);
            s.Page.ActiveDetailData=new StackStub{Choice=s.Candidate(200)};
            s.Candidate(100); s.ResetSelect(100,0); s.Selection(); s.Finalize();
            Check(c,w.WeaponSaid,"锻造树");
        });
        yield return Test("J03","旧铸造页回调不消耗新页同编号",(c,w)=>{
            var old=w.Weapon(); old.Built(); var s=w.Weapon(); s.Built();
            old.ResetSelect(200,0); old.Candidate(200); old.Selection(); old.PageType(1);
            s.ResetSelect(200,0); s.Candidate(200); s.Selection(); s.Finalize();
            Check(c,w.WeaponSaid,"乙，可铸造");
        });
        yield return Test("J04","武器解锁先触发一次动作计算，材料在编号通知后才刷新",(c,w)=>{
            var s=w.Weapon(); s.Built(); s.Candidate(200);
            s.ResetSelect(200,0,"CostNotEnough"); s.AddCost(201,2,1); s.Finalize(); s.Selection();
            c.Same("不沿用提前计算","0",w.WeaponSaid.Count.ToString());
            s.ResetSelect(200,0); s.Finalize(); Check(c,w.WeaponSaid,"乙，可铸造");
        });
        yield return Test("J05","已拥有动作不读残留缺料",(c,w)=>{
            var s=w.Weapon(); s.Built(); s.Candidate(200,21,true);
            s.ResetSelect(200,21,"Owned"); s.AddCost(201,2,0); s.Selection(); s.Finalize();
            Check(c,w.WeaponSaid,"乙");
        });
        yield return Test("J06","强化满级不读残留缺料",(c,w)=>{
            var s=w.Equip(); s.ResetSelect(100,10,"MaxLevel"); s.AddCost(201,3,1);
            s.Focus(s.MakeCell(100,10)); s.Finalize(); Check(c,w.EquipSaid,"甲，1行1格，共4格");
        });
        yield return Test("J07","强化格缺少实例仍即时读名称和位置",(c,w)=>{
            var s=w.Equip(); s.ResetSelect(100,0); s.Focus(s.MakeCell(100,0)); s.Finalize();
            Check(c,w.EquipSaid,"甲，1行1格，共4格");
        });
        yield return Test("J08","未持有且是否显示真名未知，禁止猜名",(c,w)=>{
            var s=w.Equip(); s.ResetSelect(100,10,"CostNotEnough"); s.AddCost(201,3,0).IsShowUnkownItem=null!;
            s.Focus(s.MakeCell(100,10)); s.Finalize();
            Check(c,w.EquipSaid,"甲，1行1格，共4格，缺少材料");
        });
        yield return Test("J09","缺失行可见标志不能念出旧材料名",(c,w)=>{
            var s=w.Equip(); s.ResetSelect(100,10,"CostNotEnough"); s.AddCost(201,3,0).Visable=null!;
            s.Focus(s.MakeCell(100,10)); s.Finalize();
            Check(c,w.EquipSaid,"甲，1行1格，共4格，缺少材料");
        });
        yield return Test("J10","强化页实例更换，同一格仍应播报",(c,w)=>{
            for(int i=0;i<2;i++){var s=w.Equip(); s.ResetSelect(100,10); s.Focus(s.MakeCell(100,10)); s.Finalize();}
            Check(c,w.EquipSaid,"甲，1行1格，共4格，可强化|甲，1行1格，共4格，可强化");
        });
        yield return Test("J11","连招正文引用带引号的重击，保留真正的下一标题",(c,w)=>{
            Check(c,new[]{TransformDetail.InsertMovePauses("再接续重击“破山”，可击退。轻击：起手")!},"再接续重击“破山”，可击退。……轻击：起手");
        });
        yield return Test("J12","富文本属性中的招式名不能改写",(c,w)=>{
            Check(c,new[]{TransformDetail.InsertMovePauses("<a title=\"重击：崩山\">动作</a>重击：乙")!},"<a title=\"重击：崩山\">动作</a>……重击：乙");
        });
        yield return Test("J13","已存在英文省略号，不能重复加停顿",(c,w)=>{
            Check(c,new[]{TransformDetail.InsertMovePauses("甲... 重击：乙")!},"甲... 重击：乙");
        });
        yield return Test("J14","铸造选中后详情不提供选择对象，仍应读原名",(c,w)=>{
            var s=w.Weapon(); s.Built(); s.ResetSelect(100,0); s.Selection(); s.Finalize(); s.Finalize();
            Check(c,w.WeaponSaid,"甲");
        });
    }
}
}
