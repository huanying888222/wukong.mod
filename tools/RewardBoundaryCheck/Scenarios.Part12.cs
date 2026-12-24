using System.Threading;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static void Case1701()
    {
        UseTolk();
        SetupBasic();
        SetDirectAvailable();
        Input("无横幅，直连被提示。长弹窗占住时快速连续三次模拟菜单焦点输出（interrupt=true,bypassSuppress=true）；放行旧弹窗后核对顺序");
        Expect("焦点输出模拟（非真实F3）：三条主动通道立即逐句进入Tolk，不等待旧弹窗；顺序和参数均正确，无横幅占用");

        var p = new DemoPage { TxtTitle = "提示", TxtContent = "长弹窗" };
        p.PageID = (int)EnPageID.SimpleTips;
        GSG.UIMgr!.Show(p);

        var entered = new ManualResetEventSlim(false);
        var gate = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == "提示。长弹窗")
            {
                entered.Set();
                if (!gate.Wait(15000)) throw new TimeoutException("旧弹窗未放行");
            }
            return new DirectReply();
        };

        PopupSpeaker.NotifyPageActivated(EnPageID.SimpleTips);
        WaitOrFail(() => entered.IsSet, 3000, "旧弹窗占住直连");

        A11yTolk.Speak("菜单项一", interrupt: true, bypassSuppress: true);
        A11yTolk.Speak("菜单项二", interrupt: true, bypassSuppress: true);
        A11yTolk.Speak("菜单项三", interrupt: true, bypassSuppress: true);

        NeedTolkReceives("菜单项一", "菜单项二", "菜单项三");
        var rec = Of("tolk-receive");
        Need(rec.All(e => e.Interrupt && e.BypassSuppress && !e.BypassBannerHold),
             "三条焦点模拟的参数应全部为 interrupt=true、bypassSuppress=true、bypassBannerHold=false");
        Need(Of("direct-enter").Count == 1 && Of("direct-result").Count == 0,
             "旧弹窗应仍占着直连，焦点输出不得等待或进入直连");
        Need(Of("tolk-hold-begin").Count == 0, "无横幅时不应出现横幅占用");

        gate.Set();
        WaitOrFail(() => Of("direct-result").Any(e => e.Text == "提示。长弹窗" && e.Result == "Marked"),
            5000, "旧弹窗直连完成");
        PumpFor(100);

        NeedDeliveries("菜单项一", "菜单项二", "菜单项三", "提示。长弹窗");
        NeedHistory(1, 1);
        NeedPopupEvents("提示。长弹窗");
        NeedRoutes(("GeneralPopup", "提示。长弹窗"));
        Need(Of("direct-enter").Count == 1, "三条焦点不得进入直连");
    }

    static void Case1801()
    {
        UseTolk();
        SetupBasic();
        Input("50号页先播报停止前已生成复查；等待真实窗口任务入队后把正文改为停止后不应新增；按BeginStop→退订→BannerHold.Stop→PopupSpeaker.Stop→PassiveSpeech.Stop卸载，再放行迟到窗口任务");
        Expect("停止前复查保留；停止后放行的窗口任务真正执行但新增复查、事件、路由与语音均为零");

        var p = new DemoPage { TxtTitle = "提示", TxtContent = "停止前已生成复查" };
        ShowActivated(p, EnPageID.SimpleTips);
        NeedHistory(1, 1);
        NeedPopupEvents("提示。停止前已生成复查");
        NeedRoutes(("GeneralPopup", "提示。停止前已生成复查"));
        NeedTolkReceives("提示。停止前已生成复查");
        RecordSnapshot("停止前 history-call=1，已有复查来自停止前，不是卸载后新增");

        WaitNoPump(() => Of("game-queued").Any(e => e.Detail == "OnWindowTick"), 3000, "停止前窗口任务入队");
        Need(Of("game-executed").Count == _setupGameExecuted, "窗口任务放行前不应已经执行");
        p.TxtContent = "停止后不应新增";

        UnloadSequence();
        Need(Of("game-executed").Count == _setupGameExecuted, "卸载后、放行前迟到任务仍未执行");
        FThreading.PumpAll();
        Need(Of("game-executed").Any(e => e.Detail == "OnWindowTick"), "迟到的 OnWindowTick 窗口任务必须真正执行");
        PumpFor(100);

        NeedHistory(1, 1);
        NeedDeliveries("提示。停止前已生成复查");
        NeedPopupEvents("提示。停止前已生成复查");
        NeedRoutes(("GeneralPopup", "提示。停止前已生成复查"));
        NeedTolkReceives("提示。停止前已生成复查");
    }
}
