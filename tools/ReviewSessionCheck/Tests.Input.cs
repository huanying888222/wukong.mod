using UnrealEngine.InputCore;
using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Features.Control;
using WkAccess.BM.UI;

namespace WkAccess.ReviewSessionCheck;

internal sealed class InputHarness
{
    public int WheelUpActions, WheelDownActions, WheelUpInjected, WheelDownInjected, OtherActions, OtherInjected, StoryActions;
    public KeyTable.Entry WheelUp = null!, WheelDown = null!, Other = null!;
    int _setupCount;

    public void Setup(int historyCount = 45)
    {
        KeyboardPoller.Stop();
        _setupCount++;
        UObject world = new();
        WkAccess.A11y.UE.WkUtils.World = world;
        GameWindow.Foreground = true;
        ControlCameraInput.Reset();
        MouseHoldKeys.RecheckCount = 0;
        A11yTolk.ClearCalls();
        BannerHold.ClearBanners();
        MonotonicClock.Set(200_000);

        KeyTable.Init();
        WheelUp = KeyTable.Add("kb.item.wheelUp", "丹药格往前", EKeys.PageUp, WheelUpAction);
        WheelDown = KeyTable.Add("kb.item.wheelDown", "丹药格往后", EKeys.PageDown, WheelDownAction);
        // 与生产复核口径相同的门卫：只有关门时才落到滚轮动作。
        KeyTable.Add("kb.menu.story", "剧情站点菜单", EKeys.F2, () => { if (!ReviewMode.IsOpen) StoryActions++; });
        KeyTable.RebuildIndex();

        string dir = TestEnv.Dir("input");
        SpeechHistory.Init(dir);
        for (int i = 1; i <= historyCount; i++) SpeechHistory.Add($"条目{i:D3}");
        ReviewMode.Stop();
        ReviewMode.Start();

        KeyboardPoller.Start();
        KeyboardPoller.TryInit(world);
        Check.Equal(1, BGW_EventCollection.Instance.KeyDownCount, "KeyboardPoller 应只订阅一份 KeyDown");
        Check.Equal(1, BGW_EventCollection.Instance.KeyUpCount, "KeyboardPoller 应只订阅一份 KeyUp");
    }

    void WheelUpAction()
    {
        WheelUpActions++;
        if (!ReviewMode.IsOpen) WheelUpInjected++;
    }

    void WheelDownAction()
    {
        WheelDownActions++;
        if (!ReviewMode.IsOpen) WheelDownInjected++;
    }

    public void Tap(FKey key, bool shift = false, bool ctrl = false, bool alt = false)
    {
        Down(key, shift, ctrl, alt);
        Up(key);
    }

    public void Down(FKey key, bool shift = false, bool ctrl = false, bool alt = false)
    {
        ControlCameraInput.Reset();
        if (shift) ControlCameraInput.Set(0x10, true);
        if (ctrl) ControlCameraInput.Set(0x11, true);
        if (alt) ControlCameraInput.Set(0x12, true);
        BGW_EventCollection.Instance.RaiseKeyDown(key);
        ControlCameraInput.Reset();
    }

    public void Up(FKey key) => BGW_EventCollection.Instance.RaiseKeyUp(key);
}

internal static partial class Program
{
    static void RunInputCases()
    {
        Case("K01-Default-Closed-PagePotion", () =>
        {
            var h = new InputHarness();
            h.Setup(45);
            h.Tap(EKeys.PageUp);
            Check.Equal(1, h.WheelUpActions, "关门 PageUp 到达丹药格往前");
            Check.Equal(1, h.WheelUpInjected, "关门 PageUp 注入");
            Check.Equal(0, h.WheelDownActions, "不串 PageDown");
            Check.Equal(0, A11yTolk.Calls.Length, "关门 PageUp 不出语音历史");
            h.Tap(EKeys.PageDown);
            Check.Equal(1, h.WheelDownActions, "关门 PageDown 到达丹药格往后");
            Check.Equal(1, h.WheelDownInjected, "关门 PageDown 注入");
            Check.Equal(45, SpeechHistory.Count, "丹药切格不写历史");
            h.Tap(EKeys.F2);
            Check.Equal(1, h.StoryActions, "F2 剧情菜单原动作仍由整表匹配");
            KeyboardPoller.Stop();
            return "closed PageUp→WheelUp×1, PageDown→WheelDown×1, F2→story×1, history=45";
        });

        Case("K02-Review-PageUpOnlyHistory-NoWheel", () =>
        {
            var h = new InputHarness();
            h.Setup(45);
            ReviewMode.Toggle();
            Check.True(ReviewMode.IsOpen, "复查开");
            A11yTolk.ClearCalls();
            h.Tap(EKeys.PageUp);
            Check.Sequence(new[] { "条目025" }, A11yTolk.Calls.Select(c => c.Text), "复查门内 PageUp 读旧20");
            Check.Equal(0, h.WheelUpActions, "门内 PageUp 不得进入丹药格回调");
            Check.Equal(0, h.WheelDownActions, "不串另一格");
            Check.Equal(45, SpeechHistory.Count, "翻历史不新增记录");
            KeyboardPoller.Stop();
            return "review open + physical PageUp→'条目025'; WheelUpActions=0; history unchanged";
        });

        Case("K03-Review-PageDownOnlyHistory", () =>
        {
            var h = new InputHarness();
            h.Setup(45);
            ReviewMode.Toggle();
            A11yTolk.ClearCalls();
            h.Tap(EKeys.PageDown);
            Check.Equal("已经是最新一条。", A11yTolk.Calls.Last().Text, "在最新按 PageDown 边界");
            Check.Equal(0, h.WheelDownActions, "门内 PageDown 不进入丹药回调");
            h.Tap(EKeys.Home);
            Check.Equal("条目001", A11yTolk.Calls.Last().Text, "Home 最早");
            h.Tap(EKeys.PageDown);
            Check.Equal("条目021", A11yTolk.Calls.Last().Text, "从最早向新20");
            Check.Equal(0, h.WheelDownActions, "整段操作未进入滚轮回调");
            KeyboardPoller.Stop();
            return "PageDown@latest→boundary; Home→001; PageDown→021; WheelDownActions=0";
        });

        Case("K04-Review-HomeEndEnterRouting", () =>
        {
            var h = new InputHarness();
            h.Setup(45);
            ReviewMode.Toggle();
            A11yTolk.ClearCalls();
            h.Tap(EKeys.Home);
            Check.Equal("条目001", A11yTolk.Calls[^1].Text, "Tap Home");
            h.Tap(EKeys.End);
            Check.Equal("条目045", A11yTolk.Calls[^1].Text, "Tap End");
            h.Tap(EKeys.Home);
            h.Tap(EKeys.Enter);
            h.Tap(EKeys.Enter);
            Check.Sequence(new[] { "条目001", "条目001" }, A11yTolk.Calls.Skip(3).Select(c => c.Text), "Enter×2 重读最早当前条");
            Check.Equal(0, h.WheelUpActions + h.WheelDownActions, "未进入滚轮回调");
            Check.Equal(45, SpeechHistory.Count, "历史不增");
            KeyboardPoller.Stop();
            return "Home→001, End→045, Home, Enter×2→001/001; wheelActions=0";
        });

        Case("K05-CtrlEnterDoesNotClear", () =>
        {
            var h = new InputHarness();
            h.Setup(45);
            ReviewMode.Toggle();
            var before = SpeechHistory.Snapshot().Select(x => x.Text).ToArray();
            A11yTolk.ClearCalls();
            h.Tap(EKeys.Enter, ctrl: true);
            Check.Equal(0, A11yTolk.Calls.Length, "Ctrl+回车 静默，不重读不提示旧清空");
            Check.Equal(45, SpeechHistory.Count, "Ctrl+回车 后条数不变");
            Check.Sequence(before, SnapshotTexts(), "Ctrl+回车 后内容不变");
            Check.True(ReviewMode.IsOpen, "仍留在复查门内");
            h.Tap(EKeys.Enter);
            Check.Sequence(new[] { "条目045" }, A11yTolk.Calls.Select(c => c.Text), "随后裸回车只重读当前最新");
            Check.Equal(45, SpeechHistory.Count, "裸回车也不清");
            KeyboardPoller.Stop();
            return "Ctrl+Enter→0 speech, count45 unchanged, still open; plain Enter→045 once";
        });

        Case("K06-HeldKeyRepeatsDropped", () =>
        {
            var h = new InputHarness();
            h.Setup(45);
            ReviewMode.Toggle();
            A11yTolk.ClearCalls();
            h.Down(EKeys.PageUp);
            Check.Sequence(new[] { "条目025" }, A11yTolk.Calls.Select(c => c.Text), "首次按下生效");
            h.Down(EKeys.PageUp);
            h.Down(EKeys.PageUp);
            Check.Equal(1, A11yTolk.Calls.Length, "按住自动重复不连续翻页");
            Check.Equal(0, h.WheelUpActions, "按住期间也没有滚轮回调");
            h.Up(EKeys.PageUp);
            h.Tap(EKeys.PageUp);
            Check.Sequence(new[] { "条目025", "条目005" }, A11yTolk.Calls.Select(c => c.Text), "松开后再按才算新一下");
            KeyboardPoller.Stop();
            return "Down PageUp→025 once; two repeat Down ignored; Up+Down→005 second";
        });

        Case("K07-FastTapEveryEdgeCounts", () =>
        {
            var h = new InputHarness();
            h.Setup(45);
            ReviewMode.Toggle();
            A11yTolk.ClearCalls();
            for (int i = 0; i < 5; i++) h.Tap(EKeys.PageUp);
            Check.Sequence(new[] { "条目025", "条目005", "条目001", "已经是最旧一条。", "已经是最旧一条。" },
                A11yTolk.Calls.Select(c => c.Text), "无等待连续五次独立按下各生效一次");
            Check.Equal(0, h.WheelUpActions, "快翻不串丹药");
            KeyboardPoller.Stop();
            return "5 immediate Down/Up PageUp→025,005,001,oldest,oldest; wheelActions=0";
        });

        Case("K08-Closed-RestoresWheel", () =>
        {
            var h = new InputHarness();
            h.Setup(45);
            ReviewMode.Toggle();
            h.Tap(EKeys.PageUp);
            Check.Equal("条目025", A11yTolk.Calls[^1].Text, "门内先翻历史");
            Check.Equal(0, h.WheelUpActions, "门内无滚轮回调");
            A11yTolk.ClearCalls();
            ReviewMode.Toggle();
            h.Tap(EKeys.PageUp);
            h.Tap(EKeys.PageDown);
            Check.Equal(1, h.WheelUpInjected, "关门 PageUp 原绑定恢复");
            Check.Equal(1, h.WheelDownInjected, "关门 PageDown 原绑定恢复");
            Check.Equal(0, A11yTolk.Calls.Count(c => c.Text.StartsWith("条目", StringComparison.Ordinal)), "关门不再朗读复查条目");
            KeyboardPoller.Stop();
            return "open PageUp→history only; close→PageUp inject1, PageDown inject1";
        });

        Case("K09-ReboundWheel-ReviewStillUsesFixedPageKeys", () =>
        {
            var h = new InputHarness();
            h.Setup(45);
            KeyTable.SetKey("kb.item.wheelUp", EKeys.J, KeyTable.Req.No, KeyTable.Req.No, KeyTable.Req.No);
            Check.Equal(1, KeyConfig.Saves, "走原 SetKey 保存口，仅替身落配置");
            ReviewMode.Toggle();
            A11yTolk.ClearCalls();
            h.Tap(EKeys.PageUp);
            Check.Sequence(new[] { "条目025" }, A11yTolk.Calls.Select(c => c.Text), "原 PageUp 已改作他用，复查门内仍翻历史");
            Check.Equal(0, h.WheelUpActions, "门内 PageUp 没有走改键后的滚轮");
            h.Tap(EKeys.J);
            Check.Equal(1, h.WheelUpActions, "改键后的 J 仍由原表匹配到滚轮动作");
            Check.Equal(0, h.WheelUpInjected, "复查门内既有 MouseHoldKeys 闸压住实际注入");
            ReviewMode.Toggle();
            A11yTolk.ClearCalls();
            h.Tap(EKeys.PageUp);
            Check.Equal(0, h.WheelUpInjected, "PageUp 已不是滚轮键，关门也不恢复旧默认");
            h.Tap(EKeys.J);
            Check.Equal(1, h.WheelUpInjected, "关门后 J 恢复滚轮注入");
            Check.Equal(0, A11yTolk.Calls.Length, "关门滚轮不读历史");
            KeyboardPoller.Stop();
            return "wheelUp rebind PageUp→J: review PageUp still→025; J action reached but injected0 in review; close J injected1, PageUp injected0";
        });

        Case("K10-PageUpReassigned-OtherAction", () =>
        {
            var h = new InputHarness();
            h.Setup(45);
            KeyTable.SetKey("kb.item.wheelUp", EKeys.J, KeyTable.Req.No, KeyTable.Req.No, KeyTable.Req.No);
            h.Other = KeyTable.Add("kb.test.other", "另一个动作", EKeys.PageUp, () => { h.OtherActions++; if (!ReviewMode.IsOpen) h.OtherInjected++; });
            KeyTable.RebuildIndex();
            h.Tap(EKeys.PageUp);
            Check.Equal(1, h.OtherActions, "关门 PageUp 归玩家改绑后的另一动作");
            Check.Equal(0, h.WheelUpActions, "不会回到已被移走的滚轮动作");
            ReviewMode.Toggle();
            A11yTolk.ClearCalls();
            h.Tap(EKeys.PageUp);
            Check.Equal("条目025", A11yTolk.Calls.Last().Text, "开门 PageUp 仍只翻历史");
            Check.Equal(1, h.OtherActions, "开门时另一动作没被触发");
            Check.Equal(1, h.OtherInjected, "开门期间另一动作注入次数保持在关门前的一次");
            ReviewMode.Toggle();
            h.Tap(EKeys.PageUp);
            Check.Equal(2, h.OtherActions, "关门恢复玩家改绑后的另一动作");
            Check.Equal(2, h.OtherInjected, "关门另一动作正常执行");
            KeyboardPoller.Stop();
            return "PageUp reassigned to other after moving wheelUp→J: closed other×2; open PageUp→025 only; closed again other resumes";
        });

        Case("K11-ModifiedKeysSwallowedNoMoveNoClear", () =>
        {
            var h = new InputHarness();
            h.Setup(5);
            ReviewMode.Toggle();
            A11yTolk.ClearCalls();
            h.Tap(EKeys.PageUp, shift: true);
            h.Tap(EKeys.PageDown, ctrl: true);
            h.Tap(EKeys.Up, ctrl: true);
            h.Tap(EKeys.Home, alt: true);
            h.Tap(EKeys.Enter, ctrl: true);
            Check.Equal(0, A11yTolk.Calls.Length, "带修饰键的复查键门内全吞、不读");
            Check.Equal(0, h.WheelUpActions + h.WheelDownActions, "带修饰键也不落到滚轮");
            Check.Equal(5, SpeechHistory.Count, "未清空");
            h.Tap(EKeys.PageUp);
            Check.Equal("条目001", A11yTolk.Calls.Last().Text, "5 条仍从最新跳到最早");
            KeyboardPoller.Stop();
            return "Shift/PageUp, Ctrl/PageDown, Ctrl/Up, Alt/Home, Ctrl/Enter: 0 speech, no move, no wheel, count5";
        });
    }
}
