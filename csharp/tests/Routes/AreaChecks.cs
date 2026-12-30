using System;
using System.Collections.Generic;
using WkAccess.Core.Exploration;
using WkAccess.Core.Speech;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class AreaChecks
{
    private sealed class Fixture
    {
        private readonly Queue<Action<RouteOutput>> _pending = new();
        private readonly RouteOutput _session = new();
        public readonly AreaState State;
        public Fixture() => State = new AreaState(ReaderChecks.Labels, job => { _pending.Enqueue(job); return true; });
        public void Drain()
        {
            while (_pending.Count != 0) _pending.Dequeue()(_session);
        }
        public void Expect(string? expected, SpeechPriority priority = SpeechPriority.Ambient)
        {
            Drain();
            Output.Expect(_session, expected, priority);
        }
    }

    public static void Region()
    {
        var f = new Fixture();
        var state = f.State;
        state.Region(null, null);
        f.Expect(null);
        state.Region(" <Title>沙门村</> ", "村口");
        state.Region("沙门村", "村口");
        f.Expect("沙门村\n村口");
        state.Region("沙门村", "村口");
        f.Expect(null);
        state.Region(null, "桥下");
        f.Expect("桥下");
        state.Region("山口", "山口");
        state.Region(null, null);
        f.Expect(null);
        state.Region("山口", "山口");
        f.Expect("山口");
        state.Region("上个场景", null);
        state.Suspend();
        f.Expect(null);
        state.Region("新场景", null);
        f.Expect("新场景");
    }

    public static void Revival()
    {
        var f = new Fixture();
        var s = f.State;
        s.ObserveLife(false, true, true);
        f.Expect(null);
        s.ObserveLife(true, true, true);
        s.ObserveLife(true, false, false);
        f.Expect("已死亡", SpeechPriority.Event);
        s.Suspend();
        s.ObserveLife(false, false, true);
        Require(s.AwaitingRevival, "loading erased a death");
        f.Expect(null);
        s.ObserveLife(false, true, false);
        f.Expect("已复活", SpeechPriority.Event);
        s.ObserveLife(false, true, false);
        s.ObserveLife(false, false, true);
        f.Expect(null);
        s.ObserveLife(false, true, true);
        s.ObserveLife(false, true, true);
        f.Expect("已恢复操作", SpeechPriority.Event);
        Require(!s.AwaitingRevival, "stuck in revival");
        s.ObserveLife(true, false, false);
        // RouteContext.Post 直接投递到读屏器。已发出的死亡提示不会因随后离场而撤回。
        f.Expect("已死亡", SpeechPriority.Event);
        s.Clear();
        Require(!s.AwaitingRevival, "death state survived clearing scene");
        s.ObserveLife(false, true, true);
        f.Expect(null);
    }

    public static void Cloud()
    {
        var f = new Fixture();
        var s = f.State;
        s.Cloud(CloudState.Hidden);
        s.Cloud(CloudState.Unknown);
        f.Expect(null);
        s.Cloud(CloudState.Ready);
        s.Cloud(CloudState.Blocked);
        f.Expect("筋斗云暂不可用");
        s.Cloud(CloudState.Blocked);
        f.Expect(null);
        s.Cloud(CloudState.Ready);
        f.Expect("筋斗云可用");
        s.Cloud(CloudState.CannotLand);
        f.Expect("暂时不能下云");
        s.Cloud(CloudState.CanLand);
        f.Expect("可以下云");
        s.Cloud(CloudState.Ready);
        s.Cloud(CloudState.Hidden);
        f.Expect(null);
        s.Cloud(CloudState.Unknown);
        f.Expect(null);
        s.Cloud(CloudState.Ready);
        s.Suspend();
        f.Expect(null);
        s.Cloud(CloudState.Ready);
        f.Expect("筋斗云可用");
    }
}
