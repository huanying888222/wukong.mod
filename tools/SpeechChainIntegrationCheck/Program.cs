using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using WkAccess.A11y;

namespace WkAccess.A11y;

public enum EnPageID { Defeated = 24 }

public static class Program
{
    const int ExitOk = 0, ExitFail = 3, ExitError = 4;

    static readonly string[] SourceNames =
    {
        "GuidePopbox", "ItemDrop", "BenchMarkResult", "ProgressReward", "GeneralPopup",
        "ChapterAward", "EndCredits", "CombatTracker", "BossRushSettlement",
    };
    static readonly string[] Texts =
    {
        "引导", "掉落", "性能", "打坐升级", "通用弹窗", "通关结算", "片尾", "战斗追踪", "Boss结算",
    };

    static List<Ev> Of(string kind) => Sim.Snapshot().Where(e => e.Kind == kind).ToList();
    static string[] TextsOf(string kind) => Of(kind).OrderBy(e => e.Seq).Select(e => e.Text).ToArray();
    static void Need(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Wait(Func<bool> cond, int ms, string what)
    {
        if (!Sim.WaitFor(cond, ms)) throw new Exception($"等待超时（{ms}ms）：{what}");
    }
    static List<string> QueueSnapshot()
    {
        var field = typeof(PassiveSpeech).GetField("_queue", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        var lk = typeof(PassiveSpeech).GetField("_lock", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.GetValue(null)!;
        lock (lk)
        {
            var raw = (System.Collections.IEnumerable)field.GetValue(null)!;
            var result = new List<string>();
            foreach (var item in raw)
            {
                if (item == null) throw new Exception("被动队列出现空项");
                if (item is string plain) { result.Add(plain); continue; }
                var textField = item.GetType().GetField("Text", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                if (textField == null || textField.FieldType != typeof(string))
                    throw new Exception("未知的被动队列元素结构：" + item.GetType().FullName);
                result.Add((string)(textField.GetValue(item) ?? ""));
            }
            return result;
        }
    }
    static bool IsSpeaking() => PassiveSpeech.IsSpeaking;

    public static int Main()
    {
        try
        {
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            Sim.ResetAll(); FThreading.ResetForTest(); A11yTolk.ResetForTest();
            var names = Enum.GetNames(typeof(SpeechSource));
            Need(names.SequenceEqual(SourceNames, StringComparer.Ordinal), "SpeechSource 九项顺序不符：" + string.Join(",", names));
            for (int i = 0; i < names.Length; i++)
            {
                var src = (SpeechSource)Enum.Parse(typeof(SpeechSource), names[i]);
                Need((int)src == i, $"SpeechSource.{names[i]} 数值应为{i}");
                Need(SpeechRouter.SelectDelivery(src) == SpeechDelivery.Passive, $"SpeechSource.{names[i]} 应映射 Passive");
            }
            Console.WriteLine("通过：SpeechSource 九项 0..8 显式映射均 Passive");

            // 场景一：九来源同时排队，夹入按键与击败横幅；核对无人清队列、顺序保持。
            Sim.NvdaAvailable = true; Sim.DirectOn = false;
            PassiveSpeech.EnsureDirectProbe();
            Wait(() => Sim.DirectOn, 3000, "NVDA 直连探测");
            var gate = Sim.NewGate();
            var bannerGate = Sim.NewGate();
            Sim.DirectHandler = t =>
            {
                if (t == Texts[0]) { gate.Wait(); return new DirectReply { Result = NvdaDirect.SpeakResult.Marked }; }
                if (t == "击败横幅") { bannerGate.Wait(); return new DirectReply { Result = NvdaDirect.SpeakResult.Marked }; }
                return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
            };
            var sources = SourceNames.Select(n => (SpeechSource)Enum.Parse(typeof(SpeechSource), n)).ToArray();
            for (int i = 0; i < sources.Length; i++) SpeechRouter.Submit(sources[i], Texts[i]);
            Wait(() => Of("direct-enter").Any(e => e.Text == Texts[0]), 3000, "首句直连开口");
            Need(QueueSnapshot().SequenceEqual(Texts.Skip(1)), "九来源提交后其余八条应按序在被动队列");
            A11yTolk.Speak("玩家按键", interrupt: true);
            Need(QueueSnapshot().SequenceEqual(Texts.Skip(1)), "玩家按键不得清空被动队列");
            BannerHold.SpeakBanner("击败横幅");
            Wait(() => Of("direct-enter").Any(e => e.Text == "击败横幅"), 3000, "横幅自身直连开口");
            Need(QueueSnapshot().SequenceEqual(Texts.Skip(1)), "击败横幅不得清空被动队列");
            gate.Set();
            Thread.Sleep(180); FThreading.PumpAll();
            Need(Of("direct-result").Count(e => e.Result == "Marked") == 1, "横幅占用期间被动队列应暂停而非丢弃：direct=" + Of("direct-result").Count + " queue=" + QueueSnapshot().Count);
            Need(QueueSnapshot().SequenceEqual(Texts.Skip(1)), "横幅占用期间队列应保持八条");
            bannerGate.Set();
            Wait(() => !IsSpeaking() && QueueSnapshot().Count == 0
                        && Texts.All(t => Of("direct-result").Any(e => e.Text == t && e.Result == "Marked")), 5000, "横幅哨子放行后九来源全部直连");
            FThreading.PumpAll();
            var directOrder = Of("direct-result").Where(e => e.Result == "Marked" && e.Text != "击败横幅").OrderBy(e => e.Seq).Select(e => e.Text).ToArray();
            Need(directOrder.SequenceEqual(Texts), "九来源直连顺序不符：" + string.Join("|", directOrder));
            Need(TextsOf("tolk-receive").SequenceEqual(new[] { "玩家按键" }), "按键应走主动Tolk且不被队列覆盖；横幅直连走哨子通道");
            Console.WriteLine("通过：九来源混合排队 + 按键 + 横幅，队列无丢失且放闸后按原顺序九句送齐");

            // 场景二：静音闸只丢当前、不补播；解静音后新句正常。
            A11yTolk.Suppressed = true;
            SpeechRouter.Submit(SpeechSource.GeneralPopup, "静音弹窗");
            SpeechRouter.Submit(SpeechSource.ItemDrop, "静音掉落");
            Need(Of("tolk-suppressed").Count == 2, "静音两条应各留一次抑制记录");
            int directBefore = Of("direct-result").Count;
            A11yTolk.Suppressed = false;
            SpeechRouter.Submit(SpeechSource.ProgressReward, "解静音打坐");
            Wait(() => Of("direct-result").Any(e => e.Text == "解静音打坐" && e.Result == "Marked"), 3000, "解静音后新句送达");
            Need(!Of("direct-result").Any(e => e.Text.StartsWith("静音")), "解静音不得补播先前被静音的两句");
            Need(Of("direct-result").Count(e => e.Result == "Marked" && e.Text != "击败横幅") == 10, "静音两句不进直连送达，解静音新句应为第10句来源直连");
            Need(Of("tolk-receive").Count == 1, "静音句不得出现在Tolk实收中");
            Console.WriteLine("通过：静音闸丢当前不补，解静音不影响新句顺序");

            // 场景三：模块单条清理只删同文；显式卸载才清空队列并停线程。
            var unloadBannerGate = Sim.NewGate();
            Sim.DirectHandler = t =>
            {
                if (t == "卸载前横幅") { unloadBannerGate.Wait(); return new DirectReply { Result = NvdaDirect.SpeakResult.Marked }; }
                return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
            };
            BannerHold.SpeakBanner("卸载前横幅");
            Wait(() => Of("direct-enter").Any(e => e.Text == "卸载前横幅"), 3000, "卸载前横幅占用");
            SpeechRouter.Submit(SpeechSource.ChapterAward, "无关通关结算");
            SpeechRouter.Submit(SpeechSource.GeneralPopup, "片尾台词");
            var ticket = new SpeechTicket();
            SpeechRouter.Submit(SpeechSource.EndCredits, "片尾台词", ticket);
            SpeechRouter.Submit(SpeechSource.GeneralPopup, "无关弹窗");
            Need(QueueSnapshot().SequenceEqual(new[] { "无关通关结算", "片尾台词", "片尾台词", "无关弹窗" }), "卸载前应有四条排队，其中两条同文");
            Need(PassiveSpeech.TryRemoveQueued(ticket), "按凭据清理应命中片尾自己的那一项");
            Need(QueueSnapshot().SequenceEqual(new[] { "无关通关结算", "片尾台词", "无关弹窗" }), "按凭据清理只删本行，同文旁听与无关队列都保留");
            int directBeforeStop = Of("direct-result").Count;
            BannerHold.Stop();
            PassiveSpeech.BeginStop();
            PassiveSpeech.Stop();
            Thread.Sleep(150); FThreading.PumpAll();
            Need(QueueSnapshot().Count == 0, "显式卸载后队列应清空");
            Need(Of("direct-result").Count == directBeforeStop, "显式卸载后不得再送出旧队列");
            unloadBannerGate.Set(); Thread.Sleep(50); FThreading.PumpAll();
            Console.WriteLine("通过：单条凭据清理只删本行同文、不伤其他同文与无关队列；显式卸载才清空并停止旧通道");

            Console.WriteLine();
            Console.WriteLine("混合通道核对：9/9 来源按序送达；按键/横幅不丢队；静音不补；凭据单条清理与卸载边界正确。");
            Console.WriteLine("说明：九来源由正式 SpeechRouter.Submit 提交，正式 PassiveSpeech/BannerHold/Tolk 替身执行；");
            Console.WriteLine("      各模块自身文本生成与事件入口已在 Popup/Progress/Drop/Guide/ChapterAward/EndCredits/CombatTracker/BossRush 八套专项中逐一验证。");
            return ExitOk;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("失败：" + ex.Message);
            return ex is EntryPointNotFoundException ? ExitError : ExitFail;
        }
        finally { try { Sim.ReleaseAllGates(); } catch { } }
    }

    static int DeliveryCount()
        => Of("direct-result").Count(e => e.Result == "Marked") + Of("tolk-receive").Count();
}
