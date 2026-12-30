using System.Reflection;
using b1.GSSvc;
using CsB1;
using ResB1;
using WkAccess.A11y;
using WkAccess.A11yMod.Features.Item;
using WkAccess.BM;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod.Patches;

/// <summary>
/// 第 07、10 项的事件接线，只读、不写游戏状态、不轮询。
///
/// 07：实际配置走 CSRpc.RequestActorSetShortCut / RequestActorUnSetShortCut（Unreal RPC），
/// 回包统一从 CSRpc.InvokeRpcCallBack 进入；这里在其后置核对当前玩家的真实槽位和回包结果。
/// 协作版摘录里的 &lt;CreateOnActorSetShortCutCallBack&gt; 是另一条 GSE 客户端的闭包路径，
/// 且会回收参数，不用于这里的 UI 回包。
///
/// 数量反馈由当前角色的 Evt_TriggerItemEffectReal 统一确认。
/// </summary>
internal static class QuickItemResultPatch
{
    const int SeenCapacity = 64;
    const string LogPrefix = "[随身物品结果] ";

    sealed class BindingStamp
    {
        internal readonly object Owner;
        internal readonly ulong Txn;
        internal BindingStamp(object owner, ulong txn) { Owner = owner; Txn = txn; }
    }

    static readonly object LifecycleGate = new object();
    static readonly object SeenGate = new object();
    static readonly List<BindingStamp> SeenBindings = new List<BindingStamp>();
    static object? _bindingRoot;
    static Harmony? _harmony;
    static MethodBase? _rpcTarget;
    static volatile bool _enabled;
    static volatile object? _run;

    // 原方法内部会触发其他游戏事件。一次回调跨过卸载或切档时，后置不能借用下一轮。
    internal readonly struct Scope
    {
        readonly object? _round;
        readonly object? _root;
        internal Scope(object round, object root) { _round = round; _root = root; }
        internal bool Current => _round != null && ReferenceEquals(_round, _run)
            && ReferenceEquals(_root, QuickItemResultReader.ReadSessionRoot());
    }

    static void Begin(out Scope __state)
    {
        __state = default;
        var round = _run;
        if (!_enabled || round == null) return;
        var root = QuickItemResultReader.ReadSessionRoot();
        if (root != null) __state = new Scope(round, root);
    }

    /// <summary>ModMain.Init 在 _harmony.PatchAll() 之后调用；重复调用不会叠加。</summary>
    internal static void Apply(Harmony harmony)
    {
        if (harmony == null) return;
        lock (LifecycleGate)
        {
            Stop();
            _harmony = harmony;
            bool rpc = false;
            try
            {
                var target = AccessTools.Method(typeof(CSRpc), nameof(CSRpc.InvokeRpcCallBack),
                    new[] { typeof(CSRpcAsyncRequest), typeof(bool) });
                var postfix = AccessTools.Method(typeof(QuickItemResultPatch), nameof(OnRpcCallback));
                if (target == null || postfix == null) throw new MissingMethodException("CSRpc.InvokeRpcCallBack");
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(QuickItemResultPatch), nameof(Begin)), postfix: new HarmonyMethod(postfix));
                _rpcTarget = target;
                rpc = true;
            }
            catch (Exception ex) { A11yLog.Warning(LogPrefix + "07 回包钩子挂载失败：" + ex.GetBaseException().Message); }

            if (rpc)
            {
                _run = new object();
                _enabled = true;
            }
            else _harmony = null;
        }
    }

    internal static void Stop()
    {
        lock (LifecycleGate)
        {
            _enabled = false;
            _run = null;
            var harmony = _harmony;
            var rpcTarget = _rpcTarget;
            _harmony = null;
            _rpcTarget = null;
            if (harmony != null)
            {
                try
                {
                    if (rpcTarget != null) harmony.Unpatch(rpcTarget, AccessTools.Method(typeof(QuickItemResultPatch), nameof(Begin)));
                    var rpcPostfix = AccessTools.Method(typeof(QuickItemResultPatch), nameof(OnRpcCallback));
                    if (rpcTarget != null && rpcPostfix != null) harmony.Unpatch(rpcTarget, rpcPostfix);
                }
                catch { }
            }
            lock (SeenGate) SeenBindings.Clear();
            _bindingRoot = null;
        }
    }

    static void NoteCurrentSession()
    {
        var root = QuickItemResultReader.ReadSessionRoot();
        lock (SeenGate)
        {
            if (ReferenceEquals(_bindingRoot, root)) return;
            _bindingRoot = root;
            SeenBindings.Clear();
        }
    }

    static bool AcceptBinding(CSRpc owner, CSMsg request)
    {
        ulong txn = request.Head.Txnid;
        lock (SeenGate)
        {
            for (int i = 0; i < SeenBindings.Count; i++)
            {
                var seen = SeenBindings[i];
                if (seen.Txn == txn && ReferenceEquals(seen.Owner, owner)) return false;
            }
            SeenBindings.Add(new BindingStamp(owner, txn));
            if (SeenBindings.Count > SeenCapacity) SeenBindings.RemoveAt(0);
            return true;
        }
    }

    // Harmony postfix: CSRpc.InvokeRpcCallBack(CSRpcAsyncRequest CSRpcRequestTask, bool Timeout)
    static void OnRpcCallback(CSRpc __instance, CSRpcAsyncRequest CSRpcRequestTask, bool Timeout, Scope __state)
    {
        try
        {
            if (!_enabled || !__state.Current || Timeout || __instance == null || CSRpcRequestTask == null) return;
            var request = CSRpcRequestTask.CSMsgReq;
            var response = CSRpcRequestTask.CSMsgRes;
            if (request?.Head == null || response?.Head == null) return;
            if (response.Head.Ret != MsgErrCode.ErrSuccess) return;
            var current = GSG.GamePlayer;
            if (current == null || !ReferenceEquals(__instance.GamePlayer, current)) return;

            bool isSet = request.Head.Cmd == CSMsgCmd.CsCmdActorSetShortCutReq;
            bool isUnset = request.Head.Cmd == CSMsgCmd.CsCmdActorUnSetShortCutReq;
            if (!isSet && !isUnset) return;
            if (request.Head.Txnid == 0 || request.Head.Txnid != response.Head.Txnid) return;
            if (response.Head.Cmd != (isSet ? CSMsgCmd.CsCmdActorSetShortCutRes : CSMsgCmd.CsCmdActorUnSetShortCutRes)) return;

            CSMsgActorSetShortCutReq? setRequest = null;
            CSMsgActorUnSetShortCutReq? unsetRequest = null;
            if (isSet)
            {
                setRequest = request.ActorSetShortCut?.Req;
                if (setRequest == null || response.ActorSetShortCut?.Res == null) return;
            }
            else
            {
                unsetRequest = request.ActorUnSetShortCut?.Req;
                if (unsetRequest == null || response.ActorUnSetShortCut?.Res == null) return;
            }

            NoteCurrentSession();
            if (!AcceptBinding(__instance, request)) return;
            if (!GameState.IsInGame) return;

            if (isSet) HandleSet(setRequest!);
            else HandleUnset(unsetRequest!);
        }
        catch (Exception ex) { A11yLog.Warning(LogPrefix + "07 回包读取异常：" + ex.GetBaseException().Message); }
    }

    static void HandleSet(CSMsgActorSetShortCutReq request)
    {
        int position = request.Position;
        int itemId = request.ItemId;
        if (position < 0 || position > 3 || itemId <= 0) return;
        int? actual = QuickItemResultReader.ReadSlotItemId(position);
        if (!actual.HasValue)
        {
            A11yLog.Info(LogPrefix + "配置回包到达时槽位读不到，不报成功");
            return;
        }
        if (actual.Value != itemId)
        {
            A11yLog.Info(LogPrefix + "配置回包与当前槽位不符，不报成功：槽" + position
                + " 期望" + itemId + " 实际" + actual.Value);
            return;
        }
        var text = QuickItemResultPolicy.SetSuccessText(position, itemId, actual.Value,
            QuickItemResultReader.ResolveItemName(itemId));
        if (text == null)
        {
            A11yLog.Warning(LogPrefix + "配置成功但槽位/名称无法组成完整播报，保持静默");
            return;
        }
        A11yTolk.Speak(text, interrupt: true);
    }

    static void HandleUnset(CSMsgActorUnSetShortCutReq request)
    {
        var positions = request.Positions;
        if (positions == null || positions.Count == 0) return;
        foreach (int position in positions)
            if (position < 0 || position > 3) return;
        foreach (int position in positions)
        {
            int? actual = QuickItemResultReader.ReadSlotItemId(position);
            if (!actual.HasValue)
            {
                A11yLog.Info(LogPrefix + "取消回包到达时槽位读不到，不报成功");
                return;
            }
            if (actual.Value > 0)
            {
                A11yLog.Info(LogPrefix + "取消回包已成功但槽位仍非空，不报成功：槽" + position + "=" + actual.Value);
                return;
            }
        }
        A11yLog.Info(LogPrefix + "取消配置成功");
        A11yTolk.Speak(QuickItemResultPolicy.CanceledText, interrupt: true);
    }

    // Harmony postfix: BagItemBlind.OnItemChange(ChangeReason Reason, int OldValue, int NewValue)
    // ___MyPlayerState 注入游戏原方法的私有字段；只读，不改。
}
