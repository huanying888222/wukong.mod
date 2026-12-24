using System;
using System.Collections.Generic;
using System.Threading;

namespace b1
{
    public enum EnPageID
    {
        AgreementPolicy,
        GuidePopbox,
        LoginNotice, BenchMark
    }
}

namespace WkAccess.A11y
{
    public static class Recorder
    {
        static readonly object Sync = new();
        static readonly List<string> _speeches = new();
        static readonly List<string> _errors = new();

        public static void Clear()
        {
            lock (Sync)
            {
                _speeches.Clear();
                _errors.Clear();
            }
        }

        public static void Speak(string text)
        {
            lock (Sync) _speeches.Add(text);
        }

        public static void Error(string text)
        {
            lock (Sync) _errors.Add(text);
        }

        public static string[] Speeches()
        {
            lock (Sync) return _speeches.ToArray();
        }

        public static string[] Errors()
        {
            lock (Sync) return _errors.ToArray();
        }
    }

    public static class A11yTolk
    {
        public static void Speak(string text, bool interrupt = false, bool bypassSuppress = false, bool bypassBannerHold = false)
            => Recorder.Speak(text);
    }

    public static class A11yLog
    {
        public static void Debug(string message) { }
        public static void Info(string message) { }
        public static void Warning(string message) { }
        public static void Error(string message) => Recorder.Error(message);
    }
}

public static class FThreading
{
    static readonly object Sync = new();
    static readonly List<Action> _queue = new();
    static int _enqueued;

    public static Action? BeforePost;
    public static void RunOnGameThread(Action action)
    {
        BeforePost?.Invoke();
        lock (Sync)
        {
            _queue.Add(action);
            _enqueued++;
            Monitor.PulseAll(Sync);
        }
    }

    public static int Pending
    {
        get { lock (Sync) return _queue.Count; }
    }

    public static int Enqueued
    {
        get { lock (Sync) return _enqueued; }
    }

    public static bool WaitForEnqueued(int count, int timeoutMs)
    {
        int end = System.Environment.TickCount + timeoutMs;
        lock (Sync)
        {
            while (_enqueued < count)
            {
                int remaining = end - System.Environment.TickCount;
                if (remaining <= 0) return false;
                Monitor.Wait(Sync, remaining);
            }
            return true;
        }
    }

    public static void DrainOne()
    {
        Action action;
        lock (Sync) { action = _queue[0]; _queue.RemoveAt(0); }
        action();
    }

    public static void Drain()
    {
        while (true)
        {
            Action? next = null;
            lock (Sync)
            {
                if (_queue.Count == 0) return;
                next = _queue[0];
                _queue.RemoveAt(0);
            }
            try { next(); }
            catch (Exception ex) { WkAccess.A11y.Recorder.Error("FThreading: " + ex.GetType().Name); }
        }
    }

    public static void Reset()
    {
        lock (Sync)
        {
            _queue.Clear();
            _enqueued = 0;
        }
    }
}

namespace WkAccess.BM.UI
{
    public sealed class EventSlot<T>
    {
        readonly object _sync = new();
        public static int FaultAtAdd;
        readonly List<Action<T>> _listeners = new();

        public int Count
        {
            get { lock (_sync) return _listeners.Count; }
        }

        public void Add(Action<T> handler)
        {
            if (FaultAtAdd > 0 && --FaultAtAdd == 0) throw new InvalidOperationException("订阅中断");
            lock (_sync) _listeners.Add(handler);
        }

        public void Remove(Action<T> handler)
        {
            lock (_sync)
            {
                for (int i = _listeners.Count - 1; i >= 0; i--)
                {
                    if (_listeners[i] == handler)
                    {
                        _listeners.RemoveAt(i);
                        return;
                    }
                }
            }
        }

        public void Fire(T value)
        {
            Action<T>[] snapshot;
            lock (_sync) snapshot = _listeners.ToArray();
            foreach (var listener in snapshot) listener(value);
        }

        public Action<T>[] Snapshot()
        {
            lock (_sync) return _listeners.ToArray();
        }

        public void Reset()
        {
            lock (_sync) _listeners.Clear();
        }
    }

    public static class EventSlots
    {
        public static void ResetAll()
        {
            PageHintDetector.Reset();
            BagTabAnnouncer.Reset();
            LearnTalentAnnouncer.Reset();
            EditionAwardSpeaker.Reset();
            SliderPageDetector.Reset();
            ShopAnnouncer.Reset();
            SoulCollectAnnouncer.Reset();
            WeaponBuildAnnouncer.Reset();
            EquipBuildAnnouncer.Reset();
            FarmAnnouncer.Reset();
            SoulSkillStrengthAnnouncer.Reset();
            AlchemyAnnouncer.Reset();
            LearnLegacyTalentAnnouncer.Reset();
            BagSubTabAnnouncer.Reset();
        }
    }

    public static class AgreementPolicyScroller
    {
        static int _entered;
        public static int Entered => _entered;
        public static void OnPageEntered() => Interlocked.Increment(ref _entered);
        public static void Reset() => Interlocked.Exchange(ref _entered, 0);
    }

    public static class PageHintDetector
    {
        static readonly EventSlot<b1.EnPageID> Slot = new();
        public static bool SyncOnNextAdd;
        public static int ListenerCount => Slot.Count;
        public static event Action<b1.EnPageID>? OnPageEnter
        {
            add
            {
                if (value == null) return;
                Slot.Add(value);
                if (SyncOnNextAdd) { SyncOnNextAdd = false; Fire(b1.EnPageID.AgreementPolicy); }
            }
            remove { if (value != null) Slot.Remove(value); }
        }
        public static void Fire(b1.EnPageID page) => Slot.Fire(page);
        public static Action<b1.EnPageID>[] Snapshot() => Slot.Snapshot();
        public static void Reset() { Slot.Reset(); SyncOnNextAdd = false; }
    }

    public static class BagTabAnnouncer
    {
        static readonly EventSlot<string> Slot = new();
        public static bool SyncOnNextAdd;
        public static int ListenerCount => Slot.Count;
        public static event Action<string>? OnTabEnter
        {
            add
            {
                if (value == null) return;
                Slot.Add(value);
                if (SyncOnNextAdd) { SyncOnNextAdd = false; Fire("同步页签"); }
            }
            remove { if (value != null) Slot.Remove(value); }
        }
        public static void Fire(string tab) => Slot.Fire(tab);
        public static Action<string>[] Snapshot() => Slot.Snapshot();
        public static void Reset() { Slot.Reset(); SyncOnNextAdd = false; }
    }

    public static class LearnTalentAnnouncer
    {
        public static int PageVersion { get; private set; }
        public static void ClosePage() => PageVersion++;
        static readonly EventSlot<string> Slot = new();
        public static bool SyncOnNextAdd;
        public static int ListenerCount => Slot.Count;
        public static event Action<string>? OnDetailReady
        {
            add
            {
                if (value == null) return;
                Slot.Add(value);
                if (SyncOnNextAdd) { SyncOnNextAdd = false; Fire("同步学习详情"); }
            }
            remove { if (value != null) Slot.Remove(value); }
        }
        public static void Fire(string detail) => Slot.Fire(detail);
        public static Action<string>[] Snapshot() => Slot.Snapshot();
        public static void Reset() { Slot.Reset(); SyncOnNextAdd = false; }
    }

    public static class EditionAwardSpeaker
    {
        static readonly EventSlot<string> Slot = new();
        public static bool SyncOnNextAdd;
        public static int ListenerCount => Slot.Count;
        public static event Action<string>? OnItemChanged
        {
            add
            {
                if (value == null) return;
                Slot.Add(value);
                if (SyncOnNextAdd) { SyncOnNextAdd = false; Fire("同步谢礼"); }
            }
            remove { if (value != null) Slot.Remove(value); }
        }
        public static void Fire(string text) => Slot.Fire(text);
        public static Action<string>[] Snapshot() => Slot.Snapshot();
        public static void Reset() { Slot.Reset(); SyncOnNextAdd = false; }
    }

    public static class SliderPageDetector
    {
        static readonly object Sync = new();
        static readonly List<Action> Listeners = new();
        public static bool SyncOnNextAdd;
        public static int ListenerCount { get { lock (Sync) return Listeners.Count; } }
        public static event Action? OnSliderEnter
        {
            add
            {
                if (value == null) return;
                lock (Sync) Listeners.Add(value);
                if (SyncOnNextAdd) { SyncOnNextAdd = false; Fire(); }
            }
            remove
            {
                if (value == null) return;
                lock (Sync)
                {
                    for (int i = Listeners.Count - 1; i >= 0; i--)
                    {
                        if (Listeners[i] == value) { Listeners.RemoveAt(i); return; }
                    }
                }
            }
        }
        public static void Fire()
        {
            Action[] snapshot;
            lock (Sync) snapshot = Listeners.ToArray();
            foreach (var listener in snapshot) listener();
        }
        public static void Reset() { lock (Sync) Listeners.Clear(); SyncOnNextAdd = false; }
    }

    public static class ShopAnnouncer
    {
        static readonly EventSlot<string> Slot = new();
        public static bool SyncOnNextAdd;
        public static int ListenerCount => Slot.Count;
        public static event Action<string>? OnAnnounce
        {
            add
            {
                if (value == null) return;
                Slot.Add(value);
                if (SyncOnNextAdd) { SyncOnNextAdd = false; Fire("同步商店"); }
            }
            remove { if (value != null) Slot.Remove(value); }
        }
        public static void Fire(string text) => Slot.Fire(text);
        public static Action<string>[] Snapshot() => Slot.Snapshot();
        public static void Reset() { Slot.Reset(); SyncOnNextAdd = false; }
    }

    public static class SoulCollectAnnouncer
    {
        static readonly EventSlot<string> Slot = new();
        public static bool SyncOnNextAdd;
        public static int ListenerCount => Slot.Count;
        public static event Action<string>? OnAnnounce
        {
            add
            {
                if (value == null) return;
                Slot.Add(value);
                if (SyncOnNextAdd) { SyncOnNextAdd = false; Fire("同步精魂"); }
            }
            remove { if (value != null) Slot.Remove(value); }
        }
        public static void Fire(string text) => Slot.Fire(text);
        public static Action<string>[] Snapshot() => Slot.Snapshot();
        public static void Reset() { Slot.Reset(); SyncOnNextAdd = false; }
    }

    public static class WeaponBuildAnnouncer
    {
        static readonly EventSlot<string> Slot = new();
        public static bool SyncOnNextAdd;
        public static int ListenerCount => Slot.Count;
        public static event Action<string>? OnAnnounce
        {
            add
            {
                if (value == null) return;
                Slot.Add(value);
                if (SyncOnNextAdd) { SyncOnNextAdd = false; Fire("同步兵器"); }
            }
            remove { if (value != null) Slot.Remove(value); }
        }
        public static void Fire(string text) => Slot.Fire(text);
        public static Action<string>[] Snapshot() => Slot.Snapshot();
        public static void Reset() { Slot.Reset(); SyncOnNextAdd = false; }
    }

    public static class EquipBuildAnnouncer
    {
        static readonly EventSlot<string> Slot = new();
        public static bool SyncOnNextAdd;
        public static int ListenerCount => Slot.Count;
        public static event Action<string>? OnAnnounce
        {
            add
            {
                if (value == null) return;
                Slot.Add(value);
                if (SyncOnNextAdd) { SyncOnNextAdd = false; Fire("同步披挂"); }
            }
            remove { if (value != null) Slot.Remove(value); }
        }
        public static void Fire(string text) => Slot.Fire(text);
        public static Action<string>[] Snapshot() => Slot.Snapshot();
        public static void Reset() { Slot.Reset(); SyncOnNextAdd = false; }
    }

    public static class FarmAnnouncer
    {
        static readonly EventSlot<string> Slot = new();
        public static bool SyncOnNextAdd;
        public static int ListenerCount => Slot.Count;
        public static event Action<string>? OnAnnounce
        {
            add
            {
                if (value == null) return;
                Slot.Add(value);
                if (SyncOnNextAdd) { SyncOnNextAdd = false; Fire("同步种植"); }
            }
            remove { if (value != null) Slot.Remove(value); }
        }
        public static void Fire(string text) => Slot.Fire(text);
        public static Action<string>[] Snapshot() => Slot.Snapshot();
        public static void Reset() { Slot.Reset(); SyncOnNextAdd = false; }
    }

    public static class SoulSkillStrengthAnnouncer
    {
        static readonly EventSlot<string> Slot = new();
        public static bool SyncOnNextAdd;
        public static int ListenerCount => Slot.Count;
        public static event Action<string>? OnAnnounce
        {
            add
            {
                if (value == null) return;
                Slot.Add(value);
                if (SyncOnNextAdd) { SyncOnNextAdd = false; Fire("同步精魂强化"); }
            }
            remove { if (value != null) Slot.Remove(value); }
        }
        public static void Fire(string text) => Slot.Fire(text);
        public static Action<string>[] Snapshot() => Slot.Snapshot();
        public static void Reset() { Slot.Reset(); SyncOnNextAdd = false; }
    }

    public static class AlchemyAnnouncer
    {
        static readonly EventSlot<string> Slot = new();
        public static bool SyncOnNextAdd;
        public static int ListenerCount => Slot.Count;
        public static event Action<string>? OnAnnounce
        {
            add
            {
                if (value == null) return;
                Slot.Add(value);
                if (SyncOnNextAdd) { SyncOnNextAdd = false; Fire("同步炼丹"); }
            }
            remove { if (value != null) Slot.Remove(value); }
        }
        public static void Fire(string text) => Slot.Fire(text);
        public static Action<string>[] Snapshot() => Slot.Snapshot();
        public static void Reset() { Slot.Reset(); SyncOnNextAdd = false; }
    }

    public static class LearnLegacyTalentAnnouncer
    {
        static readonly EventSlot<string> Slot = new();
        public static bool SyncOnNextAdd;
        public static int ListenerCount => Slot.Count;
        public static event Action<string>? OnAnnounce
        {
            add
            {
                if (value == null) return;
                Slot.Add(value);
                if (SyncOnNextAdd) { SyncOnNextAdd = false; Fire("同步根器"); }
            }
            remove { if (value != null) Slot.Remove(value); }
        }
        public static void Fire(string text) => Slot.Fire(text);
        public static Action<string>[] Snapshot() => Slot.Snapshot();
        public static void Reset() { Slot.Reset(); SyncOnNextAdd = false; }
    }

    public static class BagSubTabAnnouncer
    {
        static readonly EventSlot<string> Slot = new();
        public static bool SyncOnNextAdd;
        public static int ListenerCount => Slot.Count;
        public static event Action<string>? OnAnnounce
        {
            add
            {
                if (value == null) return;
                Slot.Add(value);
                if (SyncOnNextAdd) { SyncOnNextAdd = false; Fire("同步页签"); }
            }
            remove { if (value != null) Slot.Remove(value); }
        }
        public static void Fire(string text) => Slot.Fire(text);
        public static Action<string>[] Snapshot() => Slot.Snapshot();
        public static void Reset() { Slot.Reset(); SyncOnNextAdd = false; }
    }

    public static class TalentOverviewSpeaker
    {
        public static string? BuildOverview() => null;
    }
}

namespace WkAccess.A11yMod
{
    public static class BrightnessSpeaker
    {
        public static string InitSettingEntryText() => "亮度设置";
    }
}
