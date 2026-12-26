using System.Runtime.CompilerServices;
using System.Threading;

namespace WkAccess.Tests
{
    internal static class FakeClock
    {
        internal static long Now;
    }

    internal readonly struct SpeechEntry
    {
        internal readonly string Text;
        internal readonly bool Interrupt;
        internal readonly long Time;
        internal SpeechEntry(string text, bool interrupt, long time)
        {
            Text = text;
            Interrupt = interrupt;
            Time = time;
        }
    }

    internal readonly struct LogEntry
    {
        internal readonly string Level;
        internal readonly string Message;
        internal readonly long Time;
        internal LogEntry(string level, string message, long time)
        {
            Level = level;
            Message = message;
            Time = time;
        }
    }

    /// <summary>替身读屏出口：只记录全文、打断标志、虚拟时刻，不接触真实 TTS 或系统输入。</summary>
    internal static class Recorder
    {
        static readonly object Sync = new();
        static readonly List<SpeechEntry> SpeechesList = new();
        static readonly List<LogEntry> LogList = new();

        internal static void Clear()
        {
            lock (Sync)
            {
                SpeechesList.Clear();
                LogList.Clear();
                Monitor.PulseAll(Sync);
            }
        }

        internal static void Speak(string text, bool interrupt)
        {
            lock (Sync)
            {
                SpeechesList.Add(new SpeechEntry(text, interrupt, FakeClock.Now));
                Monitor.PulseAll(Sync);
            }
        }

        internal static void Log(string level, string message)
        {
            lock (Sync) LogList.Add(new LogEntry(level, message, FakeClock.Now));
        }

        internal static SpeechEntry[] Speeches()
        {
            lock (Sync) return SpeechesList.ToArray();
        }

        internal static LogEntry[] Logs()
        {
            lock (Sync) return LogList.ToArray();
        }

        internal static bool WaitForSpeechCount(int count, int timeoutMs)
        {
            long deadline = Environment.TickCount64 + timeoutMs;
            lock (Sync)
            {
                while (SpeechesList.Count < count)
                {
                    long remaining = deadline - Environment.TickCount64;
                    if (remaining <= 0) return false;
                    Monitor.Wait(Sync, (int)Math.Min(remaining, int.MaxValue));
                }
                return true;
            }
        }
    }

    internal static class FakeWorld
    {
        internal static bool ConfirmHandling;
        internal static readonly HashSet<int> OpenPages = new();
        internal static void Reset()
        {
            ConfirmHandling = false;
            OpenPages.Clear();
            B1UI.GSUI.GSG.UIMgr.Top = null;
            WkAccess.A11yMod.Patches.GSUIPagePropWatch.CurrentPage = null;
        }
    }
}

namespace WkAccess.A11y
{
    /// <summary>与正式 MonotonicClock 同签名的虚拟时钟；只由生产代码的 Now 属性读取。</summary>
    internal static class MonotonicClock
    {
        internal static long Now => FakeClock.Now;
    }

    internal static class A11yTolk
    {
        internal static void Speak(string text, bool interrupt = false, bool bypassSuppress = false, bool bypassBannerHold = false)
            => Recorder.Speak(text, interrupt);
    }

    internal static class A11yLog
    {
        internal static void Debug(string message) => Recorder.Log("DEBUG", message);
        internal static void Info(string message) => Recorder.Log("INFO", message);
        internal static void Warning(string message) => Recorder.Log("WARN", message);
        internal static void Error(string message) => Recorder.Log("ERROR", message);
    }
}

namespace b1
{
    internal enum ChangeReason
    {
        Init,
        UiInit,
        UiClick,
    }

    /// <summary>按引用程序集行为替身的属性容器；OnValueChanged 是公开委托字段。</summary>
    internal sealed class GSUIBiProp<T>
    {
        internal delegate void ValueChangedHandler(ChangeReason Reason, T OldValue, T NewValue);
        internal ValueChangedHandler? OnValueChanged;
        T _value = default!;
        internal T Value => _value;
        internal void InitForEnumBugFix(T value) { _value = value; }
        internal bool SetValue(ChangeReason reason, T value, bool forceInvoke = false)
        {
            if (!EqualityComparer<T>.Default.Equals(_value, value))
            {
                T old = _value;
                _value = value;
                OnValueChanged?.Invoke(reason, old, _value);
                return true;
            }
            if (forceInvoke)
            {
                T old = _value;
                _value = value;
                OnValueChanged?.Invoke(reason, old, _value);
            }
            return false;
        }
    }

    internal enum EFullCompilationState
    {
        NotBegin,
        WaitUserConfirm,
        Compiling,
        WaitingAnimationStop,
        SaveCacheFile,
        ClearMemory,
        WaitClearMemoryFinish,
        WaitUserCheckDiskSize,
        Finish,
    }

    internal sealed class BGW_PSOAdaptorMgr
    {
        internal EFullCompilationState State { get; private set; }
        internal float CurrentRatio;
        internal int PercentReads;
        internal float GetCurrentCompliedPercent()
        {
            PercentReads++;
            return CurrentRatio;
        }
        internal void SetStateNative(EFullCompilationState state) => State = state;
    }
}

namespace UnrealEngine.UMG
{
    internal class UUserWidget { }
}

namespace UnrealEngine.InputCore
{
    internal struct FKey { }
}

namespace GSE.GSUI
{
    internal abstract class GSUIView { }

    internal class GSUIPage : GSUIView
    {
        internal readonly GSUIBiProp<bool> IsShowing = new();
        internal readonly GSUIBiProp<bool> CanInput = new();
        bool _blockInput;
        internal bool GetIsBlockInput() => _blockInput;
        internal void SetBlockedNative(bool blocked)
        {
            _blockInput = blocked;
            CanInput.SetValue(ChangeReason.UiClick, IsShowing.Value && !blocked);
        }
        internal void SetShowingNative(bool showing)
            {
            IsShowing.SetValue(ChangeReason.UiClick, showing);
            CanInput.SetValue(ChangeReason.UiClick, showing && !_blockInput);
        }
        protected virtual void OnUIPageConstructImpl() { }
        protected virtual void OnUIPageTickImpl(float deltaTime) { }
        protected virtual void OnUIPageDestructImpl() { }
    }
}

namespace B1UI.GSUI
{
    internal enum EnLoginNoticeState
    {
        Min,
        HealthAdvice,
        Logo,
        Declaration,
        ArchiveMark,
    }

    public enum EnPageID
    {
        LoginNotice = 61,
        ShaderCompiling = 79,
        ShaderCompilingConfirm = 86,
    }

    internal enum EUIState
    {
        Min,
        AnyKeyShow,
        AnyKeyHide,
        AnyKeyHideComplete,
    }

    internal sealed class UIManagerStub
    {
        internal GSUIPage? Top;
        internal GSUIPage? GetStackTopUIPage() => Top;
    }

    internal static class GSG
    {
        internal static readonly UIManagerStub UIMgr = new();
    }

    /// <summary>页 61 的一个子画面替身：构造参数、GetLoginNotice、ShowNotice(Action) 与引用程序集一致。</summary>
    internal class VILoginNotice
    {
        readonly EnLoginNoticeState _kind;
        internal readonly GSUIView Parent;
        internal VILoginNotice(UUserWidget widget, GSUIView parent, EnLoginNoticeState kind)
        {
            Parent = parent;
            _kind = kind;
        }

        internal EnLoginNoticeState GetLoginNotice() => _kind;
        internal int NativeShowRequests;
        internal bool ShowingNative;
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal void ShowNotice(Action onEvent)
        {
            NativeShowRequests++;
            ShowingNative = true;
        }
        internal void HideNotice(Action onEvent) => ShowingNative = false;
    }

    internal sealed class DSLoginNotice
    {
        internal readonly GSUIBiProp<List<EnLoginNoticeState>> NoticeList = new();
        internal DSLoginNotice() => NoticeList.InitForEnumBugFix(new List<EnLoginNoticeState>());
    }

    internal sealed class UILoginNotice : GSUIPage
    {
        readonly DSLoginNotice DataStore = new();
        readonly List<VILoginNotice> NoticeList = new();
        int NoticeIdx = -1;
        [MethodImpl(MethodImplOptions.NoInlining)]
        protected override void OnUIPageConstructImpl() => NoticeIdx = -1;
        internal void NativeConstruct()
        {
            OnUIPageConstructImpl();
            SetShowingNative(true);
        }
        internal VILoginNotice AddChild(EnLoginNoticeState kind)
        {
            var child = new VILoginNotice(null!, this, kind);
            NoticeList.Add(child);
            return child;
        }
        internal void SelectChild(VILoginNotice view) => NoticeIdx = NoticeList.IndexOf(view);
        internal void Rebuild() { NoticeList.Clear(); NoticeIdx = -1; }
        internal void SetNoticeListForTest(params EnLoginNoticeState[] kinds)
            => DataStore.NoticeList.InitForEnumBugFix(new List<EnLoginNoticeState>(kinds));
    }

    /// <summary>
    /// UIStartGame 的子集替身。真实字段名 UIState 是反射读取点；两种首次/非首次初始状态、
    /// OnUIAniSequenceImpl、两枚动画完成生成回调、原生任意键方法与真实结构一致。
    /// 替身只模拟原生输入，不接系统键盘/鼠标。
    /// </summary>
    internal sealed class UIStartGame : GSUIPage
    {
        readonly bool _nativeFirstShow;
        EUIState UIState;
        Action?[] _openingAnimationCallbacks = Array.Empty<Action?>();
        int _PlayerSimulation;

        internal int AnyKeyCallsFromMod;
        internal int PlayerAnyKeyCalls;
        internal int NativeTitleTicks;

        internal UIStartGame(bool nativeFirstShow = true)
        {
            _nativeFirstShow = nativeFirstShow;
        }

        protected override void OnUIPageConstructImpl()
        {
            UIState = _nativeFirstShow ? EUIState.Min : EUIState.AnyKeyHide;
            PlayAnimtionOnConstruct();
        }

        protected override void OnUIPageTickImpl(float deltaTime)
        {
            NativeTitleTicks++;
        }

        protected override void OnUIPageDestructImpl() { }

        /// <summary>替身方法名沿用游戏的可读拼写，生成回调因此带同一编译器前缀。</summary>
        void PlayAnimtionOnConstruct()
        {
            // 两个分支都捕获 this；C# 会生成实例方法 <PlayAnimtionOnConstruct>b__...，供 Harmony 按前缀找全。
            _openingAnimationCallbacks = new Action?[]
            {
                () =>
                {
                    if (UIState == EUIState.Min) UIState = EUIState.AnyKeyShow;
                },
                () =>
                {
                    if (UIState == EUIState.Min) UIState = EUIState.AnyKeyShow;
                },
            };
        }

        internal void OnUIAniSequenceImpl(string eventName)
        {
            if (eventName == "EnableAnykey") UIState = EUIState.AnyKeyShow;
            else if (eventName == "EnableClick") UIState = EUIState.AnyKeyHideComplete;
        }

        /// <summary>与真实私有输入入口同签名；替身计数用来证明 mod 从未调用。</summary>
        void OnUIActionAnyKey(FKey key)
        {
            if (Volatile.Read(ref _PlayerSimulation) != 0) PlayerAnyKeyCalls++;
            else AnyKeyCallsFromMod++;
            if (UIState != EUIState.AnyKeyShow) return;
            UIState = EUIState.AnyKeyHide;
        }

        internal void NativeConstruct(bool showAfterConstruct = true)
        {
            OnUIPageConstructImpl();
            if (showAfterConstruct) SetShowingNative(true);
        }

        internal void NativeFinishOpeningAnimation(int branch = 0)
        {
            if (branch < 0 || branch >= _openingAnimationCallbacks.Length)
                throw new ArgumentOutOfRangeException(nameof(branch));
            _openingAnimationCallbacks[branch]?.Invoke();
        }

        internal void NativeFireAniSequence(string eventName) => OnUIAniSequenceImpl(eventName);

        internal void NativeFinishAnyKeyHide() => UIState = EUIState.AnyKeyHideComplete;

        internal void NativeDestruct()
        {
            if (IsShowing.Value) SetShowingNative(false);
            OnUIPageDestructImpl();
        }

        internal void SimulatePlayerPressAnyKey()
        {
            Interlocked.Exchange(ref _PlayerSimulation, 1);
            try { OnUIActionAnyKey(default); }
            finally { Interlocked.Exchange(ref _PlayerSimulation, 0); }
        }
    }

    internal sealed class UIShaderCompiling : GSUIPage
    {
        readonly BGW_PSOAdaptorMgr _psoAdaptorMgr;
        internal int NativeTickOriginalCalls;
        internal int NativeConstructOriginalCalls;
        internal int NativeDestructOriginalCalls;
        internal int NativeStateEventCalls;

        internal UIShaderCompiling(BGW_PSOAdaptorMgr manager)
        {
            _psoAdaptorMgr = manager;
        }

        protected override void OnUIPageConstructImpl() => NativeConstructOriginalCalls++;
        protected override void OnUIPageTickImpl(float deltaTime) => NativeTickOriginalCalls++;
        protected override void OnUIPageDestructImpl() => NativeDestructOriginalCalls++;

        void OnStateChanged(EFullCompilationState oldState, EFullCompilationState newState)
            => NativeStateEventCalls++;

        internal void NativeConstruct(bool showing = true)
        {
            OnUIPageConstructImpl();
            if (showing) SetShowingNative(true);
        }

        internal void NativeTick()
        {
            OnUIPageTickImpl(0f);
        }

        internal void NativeTransition(EFullCompilationState newState)
        {
            EFullCompilationState old = _psoAdaptorMgr.State;
            _psoAdaptorMgr.SetStateNative(newState);
            OnStateChanged(old, newState);
        }

        internal void NativeRaiseStateChanged(EFullCompilationState old, EFullCompilationState newState)
        {
            _psoAdaptorMgr.SetStateNative(newState);
            OnStateChanged(old, newState);
        }

        internal void NativeDestruct()
        {
            if (IsShowing.Value) SetShowingNative(false);
            OnUIPageDestructImpl();
        }
    }
}

namespace WkAccess.BM
{
    internal static class GameState
    {
        internal static bool IsPageOpen(int pageId) => FakeWorld.OpenPages.Contains(pageId);
    }
}

namespace WkAccess.BM.UI
{
    internal static class ConfirmSpeaker
    {
        internal static bool IsHandling => FakeWorld.ConfirmHandling;
    }
}

namespace WkAccess.A11yMod.Patches
{
    /// <summary>原 LoginNoticeAnnouncer 的取页依赖；验证原提示时由测试指定页 61。</summary>
    internal static class GSUIPagePropWatch
    {
        internal static GSUIPage? CurrentPage;
        internal static GSUIPage? FindPage(int pageId) => CurrentPage;
    }
}

/// <summary>原 LoginNoticeAnnouncer 的投递依赖；测试单线程直接执行到期回调。</summary>
internal static class FThreading
{
    internal static void RunOnGameThread(Action action) => action();
}
