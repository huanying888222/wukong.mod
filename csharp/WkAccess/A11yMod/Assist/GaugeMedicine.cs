using System.Reflection;
using ArchiveB1;
using CommB1;
using CsB1;
using ResB1;

namespace WkAccess.A11yMod.Assist;

internal sealed partial class GaugeProtection
{
    // The game queues a request and processes it on a later tick. Correlate only a local,
    // game-created transaction. The write guard itself is scoped to the handler call.
    private readonly MedicineReceipt _receipt = new();
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private sealed class Use
    {
        public readonly int Id, Stock;
        public bool Captured, LocalRequest, InDebit, Protected;
        public RoleItem? Original, Copy;
        public ulong Transaction;
        public Use(int id, int stock) => (Id, Stock) = (id, stock);
    }

    [ThreadStatic] private static Use? _medicine;
    private bool _medicineInstalled;
    private static readonly FieldInfo? ItemData = typeof(BGU_DataUtil).Assembly
        .GetType("b1.BGU.BUS.BUS_PlayerItemClientSystem")?.GetField("PlayerItemData", BindingFlags.Instance | BindingFlags.NonPublic);

    private void AttachMedicine()
    {
        var ui = typeof(GSG).Assembly;
        var handler = ui.GetType("CsB1.CSRpc");
        var bag = ui.GetType("CommB1.PlayerBag");
        if (handler == null || bag == null || ItemData == null) return;
        _medicineInstalled =
            Hook(GameMethod("BGU.BUS.BUS_PlayerItemClientSystem", "OnTriggerCostItem"), nameof(Using), nameof(FinishUse)) &&
            Hook(AccessTools.DeclaredMethod(handler, "MakeBagCostItemListAsyncRequest"), nameof(Capture), after: true) &&
            Hook(AccessTools.DeclaredMethod(handler, "HandleBagCostItemListReq"), nameof(Request), nameof(FinishUse)) &&
            Hook(AccessTools.DeclaredMethod(bag, "_CostStoreAndCarryItem"), nameof(Debiting), nameof(FinishDebit)) &&
            Hook(AccessTools.PropertySetter(typeof(RoleItem), "Num"), nameof(ItemWrite));
    }

    private static void Using(UActorCompBaseCS __instance, out Use? __state)
    {
        __state = _medicine;
        _medicine = null;
        var current = _owner;
        try
        {
            if (current == null || !current._medicineInstalled || !FThreading.IsInGameThread() ||
                !CombatAssists.Enabled("battle.keepMedicine") || !current.Live(__instance.GetOwner()) ||
                CombatAssists.Value(ItemData?.GetValue(__instance), "CurUseItemId") is not int id ||
                id <= 0 || (int?)GameDBRuntime.GetItemDesc(id)?.ItemType != 4 ||
                (int?)GameDBRuntime.GetConsumeDesc(id)?.Type != 4 || GSG.GamePlayer?.RoleData?.RoleCs?.Bag is not { } bag)
                return;
            foreach (var item in bag.ItemList)
                if (item.ItemId == id && item.Num > 0) { _medicine = new Use(id, item.Num); break; }
        }
        catch (Exception error) { CombatAssists.Fault("medicine.item", error); }
    }

    private static void FinishUse(Use? __state) => _medicine = __state;

    private static int SingleMedicine(CSMsgBagCostItemListReq? request) =>
        request?.Reason == OPReason.ItemUse && request.ItemList.Count == 1 &&
        request.ItemList[0].Num == 1 ? request.ItemList[0].Id : 0;

    private static void Capture(CSRpc __instance, CSMsgBagCostItemListReq __0, CSRpcAsyncRequest __result)
    {
        var use = _medicine;
        var current = _owner;
        if (current == null || use is not { LocalRequest: false, Captured: false }) return;
        try
        {
            if (SingleMedicine(__0) != use.Id || !current.Live(current._player) ||
                GSG.GamePlayer is not { } player || !player.IsLocalPlayer() ||
                !ReferenceEquals(player.Rpc, __instance) || __result?.CSMsgReq is not { } message ||
                !ReferenceEquals(message.BagCostItemList?.Req, __0) || message.Head == null) return;
            use.Captured = current._receipt.Capture(player, __instance, message.Head.Txnid,
                use.Id, use.Stock, current._clock.ElapsedMilliseconds);
        }
        catch (Exception error) { CombatAssists.Fault("medicine.capture", error); }
    }

    private static void Request(CSRpc __instance, GamePlayer __0, CSMsgBagCostItemListReq __1, out Use? __state)
    {
        __state = _medicine;
        _medicine = null;
        var current = _owner;
        try
        {
            if (current == null || !current._medicineInstalled || !FThreading.IsInGameThread() ||
                !CombatAssists.Enabled("battle.keepMedicine") || !current.Live(current._player) ||
                __0 == null || !ReferenceEquals(__0, GSG.GamePlayer) || !__0.IsLocalPlayer() ||
                !ReferenceEquals(__0.Rpc, __instance) || __0.RoleData?.RoleCs?.Bag is not { } bag) return;
            int id = SingleMedicine(__1);
            RoleItem? held = null;
            foreach (var item in bag.ItemList)
                if (item.ItemId == id) { held = item; break; }
            ulong number = __instance.GetCurrentHandleTxnId();
            if (!current._receipt.Take(__0, __instance, number, id, held?.Num ?? 0,
                current._clock.ElapsedMilliseconds) || held == null) return;
            _medicine = new Use(id, held.Num) { LocalRequest = true, Original = held, Transaction = number };
        }
        catch (Exception error) { CombatAssists.Fault("medicine.request", error); }
    }

    private static void Debiting(PlayerBag __instance, PlayerDataMgr ___mDataMgr,
        int __0, int __1, bool __2, out bool __state)
    {
        var use = _medicine;
        __state = use?.InDebit == true;
        if (use == null) return;
        use.InDebit = false;
        try
        {
            if (!use.LocalRequest || use.Protected || use.Id != __0 || ___mDataMgr == null ||
                !ReferenceEquals(___mDataMgr.Player, GSG.GamePlayer) || __instance.CurOPReason() != OPReason.ItemUse)
                return;
            var copy = __instance.FindBagItem(__0);
            if (copy == null || copy.ItemId != use.Id || !MedicineReceipt.MatchesDebit(use.Transaction,
                __instance.CurChangeReason()?.GetRpcTransactionId(), use.Original, copy, use.Stock, copy.Num, __1, __2))
                return;
            use.Copy = copy;
            use.InDebit = true;
        }
        catch (Exception error) { CombatAssists.Fault("medicine.debit", error); }
    }

    private static void FinishDebit(bool __state) { if (_medicine != null) _medicine.InDebit = __state; }

    private static void ItemWrite(RoleItem __instance, ref int __0)
    {
        var use = _medicine;
        if (use is not { LocalRequest: true, InDebit: true, Protected: false } || __instance.ItemId != use.Id ||
            !ReferenceEquals(use.Copy, __instance) || __instance.Num != use.Stock || __0 != use.Stock - 1 ||
            !CombatAssists.Enabled("battle.keepMedicine")) return;
        var rule = new ResourceProtection(ResourceLock.BattleMedicine);
        __0 = use.Stock - rule.ItemDebit(ResourceAccess.CurrentPlayer, ResourceChange.BattleMedicineUse, true, use.Stock, 1);
        use.Protected = __0 == use.Stock;
    }
}
