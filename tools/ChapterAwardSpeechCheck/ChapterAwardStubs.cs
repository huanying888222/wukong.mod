using System;
using B1UI.GSUI;
using UnrealEngine.UMG;
using WkAccess.A11y;

namespace WkAccess.BM.UI
{
    internal static class B1WidgetResolvers
    {
        public static string? CleanRichText(string? raw)
            => string.IsNullOrWhiteSpace(raw) ? null : raw!.Trim();
    }

    // 只模拟共享空闲通知的第八批接收方，供第五批核对共享通知仍依次唤醒两页。
    public static class BossRushSettlementAnnouncer
    {
        public static event Action<string>? OnAnnounce;
        public static int IdleCallCount { get; private set; }

        public static void NotifySpeechIdle()
        {
            IdleCallCount++;
            Sim.Record("bossrush-idle", channel: "BossRush", result: "idle");
        }

        public static void ResetForTest()
        {
            OnAnnounce = null;
            IdleCallCount = 0;
        }

        public static void RaiseAnnounceForTest(string text) => OnAnnounce?.Invoke(text);
    }

    public sealed class ChapterAwardLvExpAnimParam
    {
        public int Lv;
    }

    public sealed class ChapterAwardValueProp<T>
    {
        public T? Value { get; set; }
    }

    public sealed class ChapterAwardFocusItem
    {
        public int Num { get; set; }
    }

    public sealed class ChapterAwardDataStore
    {
        public GSUIBiProp<int> Page = new();
        public GSUIBiProp<int> AddExp = new();
        public ChapterAwardValueProp<ChapterAwardLvExpAnimParam> NewLvExpAnim = new() { Value = new ChapterAwardLvExpAnimParam() };
        public ChapterAwardValueProp<ChapterAwardFocusItem> FocusItem = new() { Value = new ChapterAwardFocusItem() };
    }

    // 页 53 的正式类型名必须是 UIChapterAward；字段名与正式反射读取一致。
    public sealed class UIChapterAward : GSUIPage
    {
        public UTextBlock TxtPreChapterName = new();
        public UTextBlock TxtChapterName = new();
        public UTextBlock TxtLevel = new();
        public UTextBlock TxtNumExp = new();
        public UTextBlock TxtNumSP = new();
        public UTextBlock TxtNumResource = new();
        public UTextBlock TxtItemName = new();
        public UTextBlock TxtItemQuality = new();
        public UTextBlock TxtItemDetail = new();
        public ChapterAwardDataStore DataStore = new();

        public UIChapterAward(int pageId = 53)
        {
            PageID = pageId;
        }
    }
}