using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using b1.GSSvc;
using CsB1;
using ResB1;
using UnrealEngine.Engine;
using WkAccess.A11y;
using WkAccess.A11yMod.Patches;
using WkAccess.BM;

namespace QuickItemResultCheck;

internal sealed class CheckFailed : Exception
{
    internal CheckFailed(string message) : base(message) { }
}

internal static class Check
{
    internal static void True(bool condition, string message)
    {
        if (!condition) throw new CheckFailed(message);
    }

    internal static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new CheckFailed(what + "：期望=" + Format(expected) + " 实际=" + Format(actual));
    }

    internal static void Spoken(params string[] expected)
    {
        var actual = A11yTolk.Spoken.Select(x => x.Text).ToArray();
        if (!expected.SequenceEqual(actual))
            throw new CheckFailed("播报序列不符：期望=[" + string.Join(" | ", expected) + "] 实际=[" + string.Join(" | ", actual) + "]");
    }

    static string Format<T>(T value) => value == null ? "<null>" : value.ToString() ?? "";
}

internal sealed class CaseDef
{
    internal readonly string Id;
    internal readonly string Title;
    internal readonly Action Body;
    internal CaseDef(string id, string title, Action body) { Id = id; Title = title; Body = body; }
}

internal static class Registry
{
    static readonly List<CaseDef> Cases = new();
    internal static void Add(string id, string title, Action body) => Cases.Add(new CaseDef(id, title, body));
    internal static IReadOnlyList<CaseDef> All => Cases;
}

/// <summary>
/// 每个场景使用独立业务状态。正式源码直接编译进本程序集，Harmony 真挂到这里的
/// CSRpc.InvokeRpcCallBack 与 BagItemBlind.OnItemChange 替身上；游戏对象、配置表、
/// 设备/场景状态和读屏输出均为可控替身。
/// </summary>
internal sealed class Fixture : IDisposable
{
    internal readonly string CaseId;
    internal readonly Harmony Harmony;
    internal FakeGamePlayer Player;
    internal FakeBagHelper Bag;
    internal UWorld World;
    internal APawn ControlledPawn;
    internal APlayerState State;
    internal CSRpc Rpc;
    internal ulong Txn;
    readonly Dictionary<int, BagItemBlind> _blinds = new();
    bool _disposed;

    internal Fixture(string caseId, bool apply = true)
    {
        CaseId = caseId;
        GameDBRuntime.Reset();
        GameState.Reset();
        A11yLog.Reset();
        A11yTolk.Reset();
        WkAccess.A11yMod.EnvironmentScanSpeaker.InputPageBlocked = false;
        WkAccess.BM.Navigation.NavMenu.CurrentMode = WkAccess.BM.Navigation.NavMenu.Mode.Idle;

        World = new UWorld();
        ControlledPawn = new APawn();
        State = new APlayerState { Pawn = ControlledPawn };
        Player = new FakeGamePlayer();
        Bag = Player.BagHelper;
        GSG.GamePlayer = Player;
        WkAccess.A11y.UE.WkUtils.World = World;
        WkAccess.A11y.UE.WkUtils.Controlled = ControlledPawn;
        Rpc = new CSRpc { GamePlayer = Player };
        Txn = 1000;

        Harmony = new Harmony("QuickItemResultCheck." + caseId + "." + Guid.NewGuid().ToString("N"));
        if (apply) QuickItemResultPatch.Apply(Harmony);
    }

    internal void SetCount(int itemId, int count) => Bag.Counts[itemId] = count;

    internal ShortcutSlot SetSlot(int position, int itemId)
    {
        foreach (var slot in Player.Actor.Wear.ShortcutsList.ValueList)
        {
            if (slot.Position == position)
            {
                slot.ItemId = itemId;
                return slot;
            }
        }
        var added = new ShortcutSlot { Position = position, ItemId = itemId };
        Player.Actor.Wear.ShortcutsList.ValueList.Add(added);
        return added;
    }

    internal int Slot(int position)
    {
        foreach (var slot in Player.Actor.Wear.ShortcutsList.ValueList)
            if (slot.Position == position) return slot.ItemId;
        return 0;
    }

    internal BagItemBlind NewBlind(APlayerState state, int itemId) => new(state, itemId);

    internal BagItemBlind Blind(int itemId)
    {
        if (!_blinds.TryGetValue(itemId, out var blind))
        {
            blind = new BagItemBlind(State, itemId);
            _blinds[itemId] = blind;
        }
        return blind;
    }

    /// <summary>游戏先写新数量并触发回调；这里保持同一顺序。</summary>
    internal void Quantity(int itemId, int before, int after, ChangeReason? reason = null, BagItemBlind? blind = null)
    {
        SetCount(itemId, after);
        (blind ?? Blind(itemId)).OnItemChange(reason ?? ChangeReason.Server(OPReason.ItemUse), before, after);
    }

    internal ulong NextTxn() => ++Txn;

    internal CSRpcAsyncRequest SetRequest(int position, int itemId, ulong? txn = null)
    {
        ulong id = txn ?? NextTxn();
        return new CSRpcAsyncRequest
        {
            CSMsgReq = new CSMsg
            {
                Head = new CSMsgHead { Cmd = CSMsgCmd.CsCmdActorSetShortCutReq, Txnid = id },
                ActorSetShortCut = new CSMsgActorSetShortCut
                {
                    Req = new CSMsgActorSetShortCutReq { Position = position, ItemId = itemId }
                }
            },
            CSMsgRes = new CSMsg
            {
                Head = new CSMsgHead { Cmd = CSMsgCmd.CsCmdActorSetShortCutRes, Txnid = id, Ret = MsgErrCode.ErrSuccess },
                ActorSetShortCut = new CSMsgActorSetShortCut { Res = new CSMsgActorSetShortCutRes() }
            }
        };
    }

    internal CSRpcAsyncRequest UnsetRequest(IEnumerable<int> positions, ulong? txn = null)
    {
        ulong id = txn ?? NextTxn();
        var req = new CSMsgActorUnSetShortCutReq();
        req.Positions.AddRange(positions);
        return new CSRpcAsyncRequest
        {
            CSMsgReq = new CSMsg
            {
                Head = new CSMsgHead { Cmd = CSMsgCmd.CsCmdActorUnSetShortCutReq, Txnid = id },
                ActorUnSetShortCut = new CSMsgActorUnSetShortCut { Req = req }
            },
            CSMsgRes = new CSMsg
            {
                Head = new CSMsgHead { Cmd = CSMsgCmd.CsCmdActorUnSetShortCutRes, Txnid = id, Ret = MsgErrCode.ErrSuccess },
                ActorUnSetShortCut = new CSMsgActorUnSetShortCut { Res = new CSMsgActorUnSetShortCutRes() }
            }
        };
    }

    internal void Deliver(CSRpcAsyncRequest task, bool timeout = false, CSRpc? owner = null)
        => (owner ?? Rpc).InvokeRpcCallBack(task, timeout);

    internal void SetSuccess(int position, int itemId)
    {
        SetSlot(position, itemId);
        Deliver(SetRequest(position, itemId));
    }

    internal void SwitchSave()
    {
        var nextWorld = new UWorld();
        var nextPawn = new APawn();
        var nextState = new APlayerState { Pawn = nextPawn };
        var nextPlayer = new FakeGamePlayer();
        var nextRpc = new CSRpc { GamePlayer = nextPlayer };
        Player = nextPlayer;
        Bag = nextPlayer.BagHelper;
        State = nextState;
        ControlledPawn = nextPawn;
        World = nextWorld;
        Rpc = nextRpc;
        _blinds.Clear();
        GSG.GamePlayer = nextPlayer;
        WkAccess.A11y.UE.WkUtils.World = nextWorld;
        WkAccess.A11y.UE.WkUtils.Controlled = nextPawn;
        GameState.CurrentLevelId++;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        QuickItemResultPatch.Stop();
        try { Harmony.UnpatchAll(Harmony.Id); } catch { }
    }
}
