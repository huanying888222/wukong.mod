using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using WkAccess;
using WkAccess.A11y;
using WkAccess.BM.UI;

internal static class Program
{
    sealed class GroupSpec
    {
        public string Name = "";
        public Action SubscribeObserver = () => { };
        public Action Fire = () => { };
        public Action ArmSync = () => { };
        public Func<int> Listeners = () => 0;
        public Func<int> Response = () => 0;
        public bool Delayed;
    }

    static readonly Dictionary<string, int> Observed = new();
    static readonly List<string> Lines = new();
    static int _failures;
    static GroupSpec[] _groups = Array.Empty<GroupSpec>();

    static int Main(string[] args)
    {
        string? outPath = null;
        for (int i = 0; i < args.Length; i++)
            if (args[i] == "--out" && i + 1 < args.Length) outPath = args[++i];

        try
        {
            _groups = BuildGroups();
            var sourceCheck = SourceChecks.Run(out var sourceLines);
            Lines.AddRange(sourceLines);
            if (!sourceCheck) Fail("源码检查存在失败项");

            Run("S01 首次初始化，14 处均只产生一次业务响应", FirstInit);
            Run("S02 重复初始化两次、三次，旁听保留且业务仍只一次", RepeatedInit);
            Run("S03 卸载一次与连续两次：旁听仍在，旧业务处理为零", Unload);
            Run("S04 同一进程连续重启三轮：每轮只接一次、每轮只响应一次", RestartRounds);
            Run("S05 留存的旧详情委托重新调用：不得借新轮存活标志出声", OldDelayedDetail);
            Run("S06 订阅动作里同步发出首条：处理器已接好且只响应一次", SyncFirstEvent);

            Run("S07 详情已投递再重启", () => CheckDetailRestart(false));
            Run("S08 详情仍在等待就重启", () => CheckDetailRestart(true));
            Run("S09 登录公告旧轮失效与重试", NoticeTests.Run);
            Run("S10 商店关闭和卸载后旧播报均失效", ShopTests.Run);
            Run("S11 战斗事件换图失败恢复扫描", AttackTests.Run);
            Run("S12 初始化中断后重试", PartialInit);
            Run("S13 同轮关页换新，迟到的旧详情作废", DetailPageChange);
            Lines.Add("S09 编译登录公告原文件；S10/S11 提取正式方法，游戏对象、页面读数、事件和扫描设备由替身提供。");
            bool ok = _failures == 0;
            string summary = ok ? "通过" : "失败";
            Lines.Add("");
            Lines.Add($"检查结论：{summary}");
            Lines.Add($"失败项：{_failures}");
            Lines.Add("替身范围：14 个事件发布者的订阅表与触发、读屏、游戏线程、协议页滚动、灵光点概览和亮度文本。");
            Lines.Add("真实执行：ModMain 的 14 处 Init 接线/DeInit 退订、三个处理方法、轮次编号与旧延时检查。");

            string text = string.Join(Environment.NewLine, Lines) + Environment.NewLine;
            Console.Write(text);
            if (outPath != null)
            {
                string? dir = Path.GetDirectoryName(Path.GetFullPath(outPath));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(outPath, text, new UTF8Encoding(false));
                if (!outPath.EndsWith(".partial", StringComparison.Ordinal)) Console.WriteLine("报告：" + Path.GetFullPath(outPath));
            }
            return ok ? 0 : 3;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("工具失败：" + ex.GetType().Name + ": " + ex.Message);
            return 4;
        }
    }

    static GroupSpec[] BuildGroups() => new[]
    {
        new GroupSpec {
            Name = "PageHint", SubscribeObserver = () => PageHintDetector.OnPageEnter += _ => Bump("PageHint"),
            Fire = () => PageHintDetector.Fire(b1.EnPageID.AgreementPolicy), ArmSync = () => PageHintDetector.SyncOnNextAdd = true,
            Listeners = () => PageHintDetector.ListenerCount, Response = () => AgreementPolicyScroller.Entered
        },
        new GroupSpec {
            Name = "BagTab", SubscribeObserver = () => BagTabAnnouncer.OnTabEnter += _ => Bump("BagTab"),
            Fire = () => BagTabAnnouncer.Fire("测试页签"), ArmSync = () => BagTabAnnouncer.SyncOnNextAdd = true,
            Listeners = () => BagTabAnnouncer.ListenerCount, Response = SpeechCount
        },
        new GroupSpec {
            Name = "LearnTalentDetail", SubscribeObserver = () => LearnTalentAnnouncer.OnDetailReady += _ => Bump("LearnTalentDetail"),
            Fire = () => LearnTalentAnnouncer.Fire("学习详情"), ArmSync = () => LearnTalentAnnouncer.SyncOnNextAdd = true,
            Listeners = () => LearnTalentAnnouncer.ListenerCount, Response = SpeechCount, Delayed = true
        },
        new GroupSpec {
            Name = "EditionAward", SubscribeObserver = () => EditionAwardSpeaker.OnItemChanged += _ => Bump("EditionAward"),
            Fire = () => EditionAwardSpeaker.Fire("版本谢礼"), ArmSync = () => EditionAwardSpeaker.SyncOnNextAdd = true,
            Listeners = () => EditionAwardSpeaker.ListenerCount, Response = SpeechCount
        },
        new GroupSpec {
            Name = "SliderPage", SubscribeObserver = () => SliderPageDetector.OnSliderEnter += () => Bump("SliderPage"),
            Fire = () => SliderPageDetector.Fire(), ArmSync = () => SliderPageDetector.SyncOnNextAdd = true,
            Listeners = () => SliderPageDetector.ListenerCount, Response = SpeechCount
        },
        Announce("Shop", t => ShopAnnouncer.Fire(t), () => ShopAnnouncer.SyncOnNextAdd = true, () => ShopAnnouncer.ListenerCount, "商店条目"),
        Announce("SoulCollect", t => SoulCollectAnnouncer.Fire(t), () => SoulCollectAnnouncer.SyncOnNextAdd = true, () => SoulCollectAnnouncer.ListenerCount, "精魂条目"),
        Announce("WeaponBuild", t => WeaponBuildAnnouncer.Fire(t), () => WeaponBuildAnnouncer.SyncOnNextAdd = true, () => WeaponBuildAnnouncer.ListenerCount, "兵器条目"),
        Announce("EquipBuild", t => EquipBuildAnnouncer.Fire(t), () => EquipBuildAnnouncer.SyncOnNextAdd = true, () => EquipBuildAnnouncer.ListenerCount, "披挂条目"),
        Announce("Farm", t => FarmAnnouncer.Fire(t), () => FarmAnnouncer.SyncOnNextAdd = true, () => FarmAnnouncer.ListenerCount, "种植条目"),
        Announce("SoulSkillStrength", t => SoulSkillStrengthAnnouncer.Fire(t), () => SoulSkillStrengthAnnouncer.SyncOnNextAdd = true, () => SoulSkillStrengthAnnouncer.ListenerCount, "精魂强化条目"),
        Announce("Alchemy", t => AlchemyAnnouncer.Fire(t), () => AlchemyAnnouncer.SyncOnNextAdd = true, () => AlchemyAnnouncer.ListenerCount, "炼丹条目"),
        Announce("LearnLegacyTalent", t => LearnLegacyTalentAnnouncer.Fire(t), () => LearnLegacyTalentAnnouncer.SyncOnNextAdd = true, () => LearnLegacyTalentAnnouncer.ListenerCount, "根器条目"),
        Announce("BagSubTab", t => BagSubTabAnnouncer.Fire(t), () => BagSubTabAnnouncer.SyncOnNextAdd = true, () => BagSubTabAnnouncer.ListenerCount, "子页签")
    };

    static GroupSpec Announce(string name, Action<string> fire, Action arm, Func<int> listeners, string text)
        => new GroupSpec
        {
            Name = name,
            SubscribeObserver = () => { },
            Fire = () => fire(text),
            ArmSync = arm,
            Listeners = listeners,
            Response = SpeechCount
        };

    static int SpeechCount() => Recorder.Speeches().Length;

    static void Bump(string name)
    {
        Observed.TryGetValue(name, out int n);
        Observed[name] = n + 1;
    }

    static void Run(string title, Action body)
    {
        Lines.Add("");
        Lines.Add("## " + title);
        int before = _failures;
        try
        {
            body();
            Lines.Add((_failures == before ? "PASS" : "FAIL") + " " + title);
        }
        catch (Exception ex)
        {
            Fail(title + " 异常：" + ex.GetType().Name + ": " + ex.Message);
        }
    }

    static void ResetHarness()
    {
        SubscriptionSnippet.ResetHarness();
        EventSlots.ResetAll();
        Recorder.Clear();
        AgreementPolicyScroller.Reset();
        FThreading.Reset();
        Observed.Clear();
        RegisterObservers();
    }

    static void RegisterObservers()
    {
        Observed["PageHint"] = 0;
        Observed["BagTab"] = 0;
        Observed["LearnTalentDetail"] = 0;
        Observed["EditionAward"] = 0;
        Observed["SliderPage"] = 0;
        Observed["Shop"] = 0;
        Observed["SoulCollect"] = 0;
        Observed["WeaponBuild"] = 0;
        Observed["EquipBuild"] = 0;
        Observed["Farm"] = 0;
        Observed["SoulSkillStrength"] = 0;
        Observed["Alchemy"] = 0;
        Observed["LearnLegacyTalent"] = 0;
        Observed["BagSubTab"] = 0;

        PageHintDetector.OnPageEnter += _ => Bump("PageHint");
        BagTabAnnouncer.OnTabEnter += _ => Bump("BagTab");
        LearnTalentAnnouncer.OnDetailReady += _ => Bump("LearnTalentDetail");
        EditionAwardSpeaker.OnItemChanged += _ => Bump("EditionAward");
        SliderPageDetector.OnSliderEnter += () => Bump("SliderPage");
        ShopAnnouncer.OnAnnounce += _ => Bump("Shop");
        SoulCollectAnnouncer.OnAnnounce += _ => Bump("SoulCollect");
        WeaponBuildAnnouncer.OnAnnounce += _ => Bump("WeaponBuild");
        EquipBuildAnnouncer.OnAnnounce += _ => Bump("EquipBuild");
        FarmAnnouncer.OnAnnounce += _ => Bump("Farm");
        SoulSkillStrengthAnnouncer.OnAnnounce += _ => Bump("SoulSkillStrength");
        AlchemyAnnouncer.OnAnnounce += _ => Bump("Alchemy");
        LearnLegacyTalentAnnouncer.OnAnnounce += _ => Bump("LearnLegacyTalent");
        BagSubTabAnnouncer.OnAnnounce += _ => Bump("BagSubTab");
    }

    static void VerifyListeners(string phase, int expected)
    {
        foreach (var g in _groups)
        {
            int actual = g.Listeners();
            if (actual != expected)
                Fail($"{phase} {g.Name} 订阅数={actual}，预期={expected}");
        }
    }

    static void FireAndCheck(string phase, int expectedResponse)
    {
        foreach (var g in _groups)
        {
            int beforeResponse = g.Response();
            int beforeObserved = Observed[g.Name];
            g.Fire();
            if (expectedResponse > 0)
            {
                if (g.Delayed)
                {
                    if (!FThreading.WaitForEnqueued(FThreading.Enqueued + 1, 3000))
                        Fail($"{phase} {g.Name} 未在 3 秒内到达游戏线程投递点");
                }
                if (g.Delayed) FThreading.Drain();
            }
            int got = g.Response() - beforeResponse;
            int observed = Observed[g.Name] - beforeObserved;
            Lines.Add($"  {phase} {g.Name}: 业务响应={got} 事件观察={observed}");
            if (got != expectedResponse)
                Fail($"{phase} {g.Name} 业务响应={got}，预期={expectedResponse}");
            if (observed != 1)
                Fail($"{phase} {g.Name} 事件观察={observed}，预期=1（旁听者未保留或被重复通知）");
        }
    }

    static void FirstInit()
    {
        ResetHarness();
        SubscriptionSnippet.InitAll();
        VerifyListeners("首次初始化后", 2);
        FireAndCheck("首次", 1);
        SubscriptionSnippet.DeInitAll();
        VerifyListeners("卸载一次后", 1);
        FireAndCheck("卸载后", 0);
        Lines.Add("  卸载后零业务响应，旁听仍收到 14 次事件。");
    }

    static void RepeatedInit()
    {
        ResetHarness();
        SubscriptionSnippet.InitAll();
        SubscriptionSnippet.InitAll();
        SubscriptionSnippet.InitAll();
        VerifyListeners("连续初始化三次后", 2);
        FireAndCheck("三次初始化", 1);
        SubscriptionSnippet.InitAll();
        VerifyListeners("再次初始化后", 2);
        FireAndCheck("再次初始化", 1);
        SubscriptionSnippet.DeInitAll();
    }

    static void Unload()
    {
        ResetHarness();
        SubscriptionSnippet.InitAll();
        SubscriptionSnippet.DeInitAll();
        SubscriptionSnippet.DeInitAll();
        VerifyListeners("连续卸载两次后", 1);
        FireAndCheck("两次卸载后", 0);
        SubscriptionSnippet.InitAll();
        FireAndCheck("重新启用", 1);
        SubscriptionSnippet.DeInitAll();
    }

    static void RestartRounds()
    {
        ResetHarness();
        for (int round = 1; round <= 3; round++)
        {
            SubscriptionSnippet.InitAll();
            VerifyListeners($"第 {round} 轮初始化后", 2);
            FireAndCheck($"第 {round} 轮", 1);
            SubscriptionSnippet.DeInitAll();
            VerifyListeners($"第 {round} 轮卸载后", 1);
            FireAndCheck($"第 {round} 轮卸载后", 0);
        }
    }

    static void WaitAndDrain(int timeoutMs = 3000)
    {
        Thread.Sleep(timeoutMs);
        FThreading.Drain();
    }

    static void OldDelayedDetail()
    {
        ResetHarness();
        SubscriptionSnippet.InitAll();
        var oldListeners = LearnTalentAnnouncer.Snapshot();
        if (oldListeners.Length != 2) Fail("旧详情委托捕获前订阅数不是 2");
        var oldDetail = oldListeners[^1];
        SubscriptionSnippet.DeInitAll();
        SubscriptionSnippet.InitAll();

        var newDetail = LearnTalentAnnouncer.Snapshot()[^1];
        LearnTalentAnnouncer.OnDetailReady -= newDetail;
        LearnTalentAnnouncer.OnDetailReady += oldDetail;
        int before = SpeechCount();
        oldDetail("旧详情 A");
        WaitAndDrain(700);
        int gotOld = SpeechCount() - before;
        Lines.Add($"  旧委托重接后调用 A：送达={gotOld}");
        if (gotOld != 0) Fail("旧详情委托借新轮存活标志出声");

        LearnTalentAnnouncer.OnDetailReady -= oldDetail;
        LearnTalentAnnouncer.OnDetailReady += newDetail;
        before = SpeechCount();
        LearnTalentAnnouncer.Fire("新详情 B");
        if (!FThreading.WaitForEnqueued(FThreading.Enqueued + 1, 3000)) Fail("新详情 B 未提交游戏线程");
        FThreading.Drain();
        int gotNew = SpeechCount() - before;
        Lines.Add($"  新轮委托调用 B：送达={gotNew}");
        if (gotNew != 1) Fail("新轮详情没有且仅有一次响应");
        SubscriptionSnippet.DeInitAll();
    }

    static void CheckDetailRestart(bool duringDelay)
    {
        ResetHarness();
        if (duringDelay) DelaySnippet.InitAll(); else SubscriptionSnippet.InitAll();
        LearnTalentAnnouncer.Fire("A");
        if (duringDelay)
        {
            var first = DetailGate.Work!;
            if (!DetailGate.Waiting.Wait(3000)) throw new TimeoutException();
            DelaySnippet.DeInitAll();
            DelaySnippet.InitAll();
            LearnTalentAnnouncer.Fire("B");
            DetailGate.Resume.Set();
            System.Threading.Tasks.Task.WaitAll(first, DetailGate.Work!);
            if (FThreading.Enqueued != 1) Fail("延时中的旧详情被投递");
            FThreading.Drain();
            DelaySnippet.DeInitAll();
        }
        else
        {
            if (!FThreading.WaitForEnqueued(1, 3000)) throw new TimeoutException();
            SubscriptionSnippet.DeInitAll();
            SubscriptionSnippet.InitAll();
            LearnTalentAnnouncer.Fire("B");
            if (!FThreading.WaitForEnqueued(2, 3000)) throw new TimeoutException();
            FThreading.Drain();
            SubscriptionSnippet.DeInitAll();
        }
        if (!Recorder.Speeches().SequenceEqual(new[] { "B" })) Fail("跨轮应只读新详情 B");
    }

    static void DetailPageChange()
    {
        ResetHarness();
        SubscriptionSnippet.InitAll();
        LearnTalentAnnouncer.Fire("A");
        if (!FThreading.WaitForEnqueued(1, 3000)) throw new TimeoutException();
        LearnTalentAnnouncer.ClosePage();
        LearnTalentAnnouncer.Fire("B");
        if (!FThreading.WaitForEnqueued(2, 3000)) throw new TimeoutException();
        FThreading.Drain();
        SubscriptionSnippet.DeInitAll();
        var spoken = Recorder.Speeches();
        if (!spoken.SequenceEqual(new[] { "B" })) Fail("同轮关页应只读 B，实际 " + string.Join(",", spoken));
    }

    static void PartialInit()
    {
        ResetHarness();
        EventSlot<string>.FaultAtAdd = 5;
        try { SubscriptionSnippet.InitAll(); Fail("未注入中断"); }
        catch (InvalidOperationException ex) when (ex.Message == "订阅中断") { }
        SubscriptionSnippet.InitAll();
        VerifyListeners("中断恢复", 2);
        FireAndCheck("中断恢复", 1);
        SubscriptionSnippet.DeInitAll();
        VerifyListeners("中断恢复卸载", 1);
    }

    static void SyncFirstEvent()
    {
        foreach (var target in _groups)
        {
            ResetHarness();
            target.ArmSync();
            SubscriptionSnippet.InitAll();
            if (target.Delayed)
            {
                if (!FThreading.WaitForEnqueued(1, 3000)) Fail($"同步首条 {target.Name} 未提交游戏线程");
                FThreading.Drain();
            }
            int got = target.Response();
            int observed = Observed[target.Name];
            Lines.Add($"  同步首条 {target.Name}: 业务响应={got} 事件观察={observed}");
            if (got != 1) Fail($"同步首条 {target.Name} 业务响应={got}");
            if (observed != 1) Fail($"同步首条 {target.Name} 事件观察={observed}");
            SubscriptionSnippet.DeInitAll();
        }
    }

    static void Fail(string message)
    {
        _failures++;
        Lines.Add("  FAIL " + message);
    }
}
