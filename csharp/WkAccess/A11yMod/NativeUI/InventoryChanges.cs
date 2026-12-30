using ArchiveB1;
using B1UI.GSSvc;
using ResB1;
using WkAccess.A11y;
using WkAccess.BM.UI;
using static WkAccess.A11yMod.NativeUI.StartupWidgets;

namespace WkAccess.A11yMod.NativeUI;

/// <summary>
/// Keep the existing native drop, XP, level and spirit-point events as their only announcers.
/// MergeRoleData adds only net debits, successful talent changes and upgrades of existing UIDs.
/// </summary>
internal static class InventoryChanges
{
    internal static void Apply(Harmony harmony)
    {
        try
        {
            var merge = AccessTools.Method(typeof(GamePlayer), nameof(GamePlayer.MergeRoleData),
                new[] { typeof(RoleDataCSSyncWrapper), typeof(ChangeReason) });
            if (merge == null || merge.ReturnType != typeof(int)) throw new MissingMethodException("GamePlayer.MergeRoleData");
            harmony.Patch(merge, prefix: new HarmonyMethod(typeof(InventoryChanges), nameof(Before)),
                postfix: new HarmonyMethod(typeof(InventoryChanges), nameof(After)));
        }
        catch (Exception ex) { NativeEvents.Warn("inventory.patch", ex); }
    }

    private sealed class Update
    {
        internal readonly RoleDataCS Role;
        internal readonly int Cycle;
        internal readonly InventoryTotals? Counts;
        internal readonly string Save;
        internal readonly ulong Txn;
        internal readonly OPReason Cause;
        internal readonly bool NativeUse;
        internal readonly ServiceChanges? Service;
        internal readonly CharacterTalentChanges? Character;

        internal Update(RoleDataCS role, string save, ChangeReason reason, OPReason cause, bool bag, bool character)
        {
            Role = role;
            Cycle = role.Actor?.NewGamePlusCount ?? -1;
            Save = save;
            Txn = reason.GetRpcTransactionId();
            NativeUse = QuickItemResultReader.IsNativeUse(reason);
            Cause = cause;
            if (bag && role.Bag != null)
            {
                Counts = Snapshot(role.Bag);
                Service = new ServiceChanges(role, cause);
            }
            if (character) Character = new CharacterTalentChanges(role, cause);
        }
    }

    private static string? Save()
    {
        if (GSG.Context == null || GSG.Context.IsDestroyed) return null;
        var archive = BGW_GameArchiveMgr.Get(GSG.Context);
        if (archive == null || archive.IsDestroyed) return null;
        string uid = archive.CurrentArchiveUid.ToString();
        return string.IsNullOrWhiteSpace(uid) || uid == "0" ? null : archive.CurrentArchiveId + "/" + uid;
    }

    private static InventoryTotals Snapshot(RoleBag bag)
    {
        var totals = new InventoryTotals();
        foreach (var stack in bag.ItemList) totals.Add(stack.ItemId, stack.Num, stack.StoreNum);
        foreach (var money in bag.MoneyList)
            if (money.MoneyType == MoneyType.Spirit) totals.Add(1002, money.MoneyValue);
        return totals;
    }

    private static void Before(GamePlayer __instance, RoleDataCSSyncWrapper __0, ChangeReason __1, out Update? __state)
    {
        __state = null;
        try
        {
            if (!NativeEvents.Active || __0 == null || __1?.From != ChangeFrom.SERVER ||
                (__0.Bag == null && __0.Actor?.Progress == null)) return;
            var cause = (OPReason)__1.Value;
            if (cause is OPReason.None or OPReason.Gm or OPReason.CreateRole or OPReason.LoginFinish or
                OPReason.LoginInitData or OPReason.OnNewGamePlus or OPReason.BattleEnter or OPReason.OnPlayerRest or
                OPReason.OnPlayerDie or OPReason.WearEquip or OPReason.SetShortcuts or OPReason.SetSpell or
                OPReason.SetDefaultShortcuts or OPReason.SetDefaultSpell or OPReason.WineSetting or
                OPReason.WinePartnerSetting or OPReason.HuluSetting or OPReason.SetSoulSkill or
                OPReason.ActorWearAccessory or OPReason.ActorUnwearAccessory || (int)cause >= 200 ||
                !Enum.IsDefined(typeof(OPReason), cause)) return;
            // Login and initialization updates must never resolve a player or a save.
            if (!ReferenceEquals(GSG.GamePlayer, __instance) || !__instance.IsLocalPlayer() ||
                __instance.RoleData?.RoleCs is not { } role || Save() is not { } save) return;
            __state = new Update(role, save, __1, cause, __0.Bag != null, __0.Actor?.Progress != null);
        }
        catch (Exception ex) { NativeEvents.Warn("inventory.before", ex); }
    }

    private static void After(GamePlayer __instance, int __result, Update? __state)
    {
        if (__result != 0 || __state == null) return;
        try
        {
            if (!NativeEvents.Active || !ReferenceEquals(__instance, GSG.GamePlayer) ||
                !ReferenceEquals(__instance.RoleData?.RoleCs, __state.Role) || __state.Save != Save()) return;
            var labels = Integration.Catalog.Labels;
            var spoken = new List<string>();
            var growth = new List<string>();
            var state = __state;
            if (state.Counts != null && state.Role.Bag is { } bag)
            {
                List<int>? confirmed = null;
                state.Counts.Compare(Snapshot(bag), (id, previous, next) =>
                {
                    // The merge has committed on the game thread. A prior positive stack also
                    // proves ownership when the last copy was spent before F2 first opened.
                    if (id != 1002 && (previous > 0 || next > 0))
                        (confirmed ??= new List<int>()).Add(id);
                    if (previous <= next) return;
                    string name = id == 1002 ? labels["result.spirit"] : Word(GameDBRuntime.GetItemDesc(id)?.Name);
                    if (name.Length == 0) return;
                    string line = string.Format(labels["item.consume"], name, previous - next);
                    string? operation = state.Txn == 0 ? null : state.Txn + "/" + (int)state.Cause;
                    SpeechHistory.AddConsumed(line, state.Save, operation, id + "/" + previous + "/" + next);
                    // Native use already reports name and remaining quantity after effect confirmation.
                    if (previous - next == 1 && (state.NativeUse || CombatFeedbackSession.IsPendingUse(id))
                        && QuickItemResultReader.IsUsableConsumable(id)) return;
                    spoken.Add(line);
                });
                if (confirmed != null && state.Cycle >= 0 && state.Role.Actor?.NewGamePlusCount == state.Cycle)
                {
                    try { global::WkAccess.Exploration.CollectionReader.Confirmed(state.Role, confirmed); }
                    catch (Exception ex) { NativeEvents.Warn("inventory.collection", ex); }
                }
            }
            state.Service?.Append(state.Role, growth, labels);
            state.Character?.Append(state.Role, growth);
            foreach (var entry in growth.Distinct())
            {
                SpeechHistory.AddGrowth(entry);
                spoken.Add(entry);
            }
            if (spoken.Count != 0) A11yTolk.Speak(string.Join("\n", spoken), interrupt: false);
        }
        catch (Exception ex) { NativeEvents.Warn("inventory.after", ex); }
    }
}
