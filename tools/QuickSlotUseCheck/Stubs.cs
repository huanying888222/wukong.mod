using System;
using System.Collections.Generic;
using WkAccess.BM.UI;

namespace WkAccess.A11y
{
    public static class A11yLog
    {
        public static readonly List<string> InfoLines = new();
        public static readonly List<string> WarningLines = new();
        public static void Info(string text) => InfoLines.Add(text);
        public static void Warning(string text) => WarningLines.Add(text);
        public static void Error(string text) => WarningLines.Add(text);
        public static void Debug(string text) { }
        public static void Reset() { InfoLines.Clear(); WarningLines.Clear(); }
    }

    public sealed class SpokenLine
    {
        public int Sequence;
        public string Text = "";
        public bool Interrupt;
        public bool BypassSuppress;
        public bool BypassBannerHold;
        public bool Interrupted;
    }

    public static class A11yTolk
    {
        static readonly List<SpokenLine> Lines = new();
        static int _active = -1;

        public static void Reset() { Lines.Clear(); _active = -1; }
        public static SpokenLine[] Spoken => Lines.ToArray();
        public static int Count => Lines.Count;

        public static void Speak(string text, bool interrupt = false, bool bypassSuppress = false, bool bypassBannerHold = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (interrupt && _active >= 0) Lines[_active].Interrupted = true;
            var line = new SpokenLine
            {
                Sequence = Lines.Count + 1,
                Text = text,
                Interrupt = interrupt,
                BypassSuppress = bypassSuppress,
                BypassBannerHold = bypassBannerHold
            };
            Lines.Add(line);
            if (interrupt || _active < 0) _active = Lines.Count - 1;
        }
    }
}

namespace WkAccess.A11y.UE
{
    public static class WkUtils
    {
        public static UnrealEngine.Engine.UWorld? World;
        public static UnrealEngine.Engine.APawn? Controlled;
        public static UnrealEngine.Engine.UWorld? GetWorld() => World;
        public static UnrealEngine.Engine.APawn? GetControlledPawn() => Controlled;
    }
}

namespace UnrealEngine.Engine
{
    public class UWorld : UnrealEngine.Runtime.UObject { }

    public class APawn
    {
        public bool IsDestroyed;
    }

    public class APlayerState
    {
        public bool IsDestroyed;
        public APawn? Pawn;
        public APawn? GetPawn() => Pawn;
    }
}

namespace WkAccess.BM
{
    public static class GameState
    {
        public static bool IsInGame = true;
        public static bool IsBattleMainShowing = true;
        public static bool IsTutorialMap;
        public static int CurrentLevelId = 100;
        public static string CurrentMapName = "test-map";
        public static void Reset()
        {
            IsInGame = true;
            IsBattleMainShowing = true;
            IsTutorialMap = false;
            CurrentLevelId = 100;
            CurrentMapName = "test-map";
        }
    }
}

namespace WkAccess.BM.Navigation
{
    public static class NavMenu
    {
        public enum Mode { Idle, Open }
        public static Mode CurrentMode = Mode.Idle;
    }
}

namespace WkAccess.A11yMod
{
    public static class EnvironmentScanSpeaker
    {
        public static bool InputPageBlocked;
        public static bool IsInputPageBlocked() => InputPageBlocked;
    }
}

namespace b1
{
    public enum EEquipSlotType
    {
        EquipWeapon = 0,
        EquipHulu = 1,
        SoulSkill = 2,
        EquipFabao = 3,
        EquipHead = 4,
        EquipUpwear = 5,
        EquipArm = 6,
        EquipFoot = 7,
    }

    public sealed class ItemDesc
    {
        public int Id;
        public string? Name;
        public ResB1.ItemType ItemType;
    }

    public sealed class ConsumeDesc
    {
        public ResB1.ConsumeType Type;
    }

    public static class GameDBRuntime
    {
        sealed class Row
        {
            internal string? Name;
            internal ResB1.ItemType Type;
            internal ResB1.ConsumeType Consume;
        }

        static readonly Dictionary<int, Row> Rows = new();

        public static void Reset()
        {
            Rows.Clear();
            Add(201, "回生丹", ResB1.ItemType.Consume, ResB1.ConsumeType.Elixir);
            Add(202, "保命丹", ResB1.ItemType.Consume, ResB1.ConsumeType.RecoverHp);
            Add(203, "朝元膏", ResB1.ItemType.Consume, ResB1.ConsumeType.RecoverMp);
            Add(204, "龙光倍力丸", ResB1.ItemType.Consume, ResB1.ConsumeType.Elixir);
            Add(205, "聚珍伏虎丸", ResB1.ItemType.Consume, ResB1.ConsumeType.Elixir);
            Add(206, "参势丸", ResB1.ItemType.Consume, ResB1.ConsumeType.Elixir);
            Add(207, "酒品", ResB1.ItemType.Consume, ResB1.ConsumeType.Wine);
            Add(208, "泡酒物", ResB1.ItemType.Consume, ResB1.ConsumeType.WinePartner);
            Add(209, "未定耗材", ResB1.ItemType.Consume, ResB1.ConsumeType.None);
            Add(301, "材料", ResB1.ItemType.Materials, ResB1.ConsumeType.None);
            Add(401, "装备", ResB1.ItemType.Equip, ResB1.ConsumeType.None);
            Add(402, "灵蕴", ResB1.ItemType.Spirit, ResB1.ConsumeType.None);
        }

        public static void Add(int id, string? name, ResB1.ItemType type, ResB1.ConsumeType consume)
            => Rows[id] = new Row { Name = name, Type = type, Consume = consume };

        public static void SetName(int id, string? name) { if (Rows.TryGetValue(id, out var row)) row.Name = name; }
        public static void SetType(int id, ResB1.ItemType type, ResB1.ConsumeType consume)
        { if (Rows.TryGetValue(id, out var row)) { row.Type = type; row.Consume = consume; } }
        public static void Remove(int id) => Rows.Remove(id);

        public static ItemDesc? GetItemDesc(int id)
            => Rows.TryGetValue(id, out var row)
                ? new ItemDesc { Id = id, Name = row.Name, ItemType = row.Type }
                : null;

        public static ConsumeDesc? GetConsumeDesc(int id)
            => Rows.TryGetValue(id, out var row) && row.Type == ResB1.ItemType.Consume
                ? new ConsumeDesc { Type = row.Consume }
                : null;
    }

    public sealed class ChangeReason
    {
        public bool FromServer;
        public ResB1.OPReason ServerReason;
        public string Label = "";

        public static readonly ChangeReason UiInit = new() { FromServer = false, Label = "UiInit" };

        public static ChangeReason Server(ResB1.OPReason reason, string? label = null)
            => new() { FromServer = true, ServerReason = reason, Label = label ?? reason.ToString() };

        public static ChangeReason Client(string label)
            => new() { FromServer = false, Label = label };
    }
}

namespace ResB1
{
    public enum ItemType
    {
        None, Spirit, Exp, Materials, Consume, TaskItem, Equip, AttrItem, Spell, WineUpgrade, HuluUpgrade,
        Recipe, TalentPoint, Catalyst, Legacy, Antique, Artifact, Map, SoulSkill, Seed, UpAccessoryLimit,
        RenZhongDai, UnlockLegacyTalent, HuluAutoUpgrade, ItemTransform
    }

    public enum ConsumeType { None, Wine, RecoverHp, RecoverMp, Elixir, WinePartner }

    public enum MsgErrCode { ErrSuccess = 0, ErrUnknown = -1, ErrRpcTimeout = 102, ErrClientCommInvalidParam = 10001 }

    public enum OPReason
    {
        None = 0, TaskFinish = 4, ItemUse = 5, TaskAward = 19, WinePartner = 21, UnitDropPickUp = 94,
        SetShortcuts = 96, ShopBuyItem = 100, PlayerCollectItem = 102, PlayerCostItem = 103,
        Alchemy = 106, WineSetting = 107, ShopSellItem = 111, BagCommDrop = 112, Gm = 2,
        BuildWeapon = 169, BagDropCollectionAward = 143, GainEditionAward = 170, UiInit = 200,
        GmInit = 206, RoleDataStoreInit = 205
    }
}

namespace CsB1
{
    public enum CSMsgCmd
    {
        None = 0, CsCmdActorSetShortCutReq, CsCmdActorSetShortCutRes,
        CsCmdActorUnSetShortCutReq, CsCmdActorUnSetShortCutRes
    }

    public sealed class CSMsgHead
    {
        public CSMsgCmd Cmd;
        public ResB1.MsgErrCode Ret;
        public ulong Txnid;
    }

    public sealed class CSMsg
    {
        public CSMsgHead Head = new();
        public CSMsgActorSetShortCut? ActorSetShortCut;
        public CSMsgActorUnSetShortCut? ActorUnSetShortCut;
    }

    public sealed class CSMsgActorSetShortCut
    {
        public CSMsgActorSetShortCutReq? Req;
        public CSMsgActorSetShortCutRes? Res;
    }

    public sealed class CSMsgActorSetShortCutReq
    {
        public int Position;
        public int ItemId;
    }

    public sealed class CSMsgActorSetShortCutRes { }

    public sealed class CSMsgActorUnSetShortCut
    {
        public CSMsgActorUnSetShortCutReq? Req;
        public CSMsgActorUnSetShortCutRes? Res;
    }

    public sealed class CSMsgActorUnSetShortCutReq
    {
        public List<int> Positions = new();
    }

    public sealed class CSMsgActorUnSetShortCutRes { }

    public sealed class CSRpcAsyncRequest
    {
        public CSMsg CSMsgReq = null!;
        public CSMsg? CSMsgRes;
        public bool BlockRpc;
    }

    public sealed class CSRpc
    {
        public B1UI.FakeGamePlayer? GamePlayer;
        public int Calls;
        public Action? Inside;
        public void InvokeRpcCallBack(CSRpcAsyncRequest CSRpcRequestTask, bool Timeout = false)
        {
            Calls++;
            Inside?.Invoke();
        }

        public static ResB1.OPReason GetServerOPReason(ChangeReason reason)
            => reason != null && reason.FromServer ? reason.ServerReason : ResB1.OPReason.None;
    }
}

namespace b1.GSSvc
{
    public sealed class BagItemBlind
    {
        public int ItemID;
        private UnrealEngine.Engine.APlayerState MyPlayerState;
        public int OriginalCalls;
        public Action<BagItemBlind, ChangeReason, int, int>? OriginalEffect;

        public BagItemBlind(UnrealEngine.Engine.APlayerState state, int itemId)
        {
            MyPlayerState = state;
            ItemID = itemId;
        }

        public void OnItemChange(ChangeReason Reason, int OldValue, int NewValue)
        {
            OriginalCalls++;
            OriginalEffect?.Invoke(this, Reason, OldValue, NewValue);
        }
    }
}

namespace B1UI
{
    public sealed class ShortcutSlot
    {
        public int Position;
        public int ItemId;
    }

    public sealed class FakeShortcutList
    {
        public List<ShortcutSlot> ValueList = new();
    }

    public sealed class FakeWear
    {
        public FakeShortcutList ShortcutsList = new();
    }

    public sealed class FakeActor
    {
        public FakeWear Wear = new();
    }

    public sealed class FakeBagHelper
    {
        public Dictionary<int, int> Counts = new();
        public bool ThrowOnRead;
        public int GetBagItemNum(int itemId)
        {
            if (ThrowOnRead) throw new InvalidOperationException("模拟背包读取失败");
            return Counts.TryGetValue(itemId, out var n) ? n : 0;
        }
    }

    public sealed class FakeGamePlayer
    {
        public FakeActor Actor = new();
        public FakeBagHelper BagHelper = new();
        public object DSRoleDataCS = new object();
    }

    public static class GSG
    {
        public static object? Context = new object();
        public static FakeGamePlayer? GamePlayer;
    }
}

namespace WkAccess.BM.UI
{
    internal static class BagItemTracker
    {
        public static string? ResolveItemName(int itemId)
            => GameDBRuntime.GetItemDesc(itemId)?.Name;
    }

    public static class B1WidgetResolvers
    {
        public static string? ResolveQuickItemNameByPos(int position)
        {
            var player = GSG.GamePlayer;
            if (player == null) return null;
            foreach (var s in player.Actor.Wear.ShortcutsList.ValueList)
                if (s.Position == position) return BagItemTracker.ResolveItemName(s.ItemId);
            return null;
        }
    }
}
