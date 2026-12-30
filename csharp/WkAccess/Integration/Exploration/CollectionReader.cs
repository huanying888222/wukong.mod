using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ArchiveB1;
using b1;
using B1UI;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;

namespace WkAccess.Exploration;

// The reader thread receives a new set of primitives, never live role or world objects.
internal static partial class CollectionReader
{
    private static readonly System.Reflection.MethodInfo? Find =
        typeof(BIC_PersistentECSData).GetMethod("FindBUCDataByGuid");
    private sealed class History
    {
        public int Cycle = -1;
        public string? Save;
        public ulong Role;
        public readonly HashSet<int> Items = new();
    }
    private static readonly ConditionalWeakTable<RoleDataCS, History> Obtained = new();

    private static History? SinceLoad(RoleDataCS data)
    {
        if (data.Actor == null || data.Base == null || data.Actor.NewGamePlusCount < 0 ||
            GSG.Context is not { IsDestroyed: false } context ||
            BGW_GameArchiveMgr.Get(context) is not { IsDestroyed: false } archive ||
            ShrineJourneyState.SaveKey(archive.CurrentArchiveId, archive.CurrentArchiveUid) is not { } save)
        {
            Obtained.Remove(data);
            return null;
        }
        var record = Obtained.GetOrCreateValue(data);
        if (record.Cycle != data.Actor.NewGamePlusCount || record.Save != save || record.Role != data.Base.Roleid)
        {
            record.Items.Clear();
            record.Cycle = data.Actor.NewGamePlusCount;
            record.Save = save;
            record.Role = data.Base.Roleid;
        }
        return record;
    }

    internal static void Confirmed(RoleDataCS data, IEnumerable<int> items)
    {
        if (!FThreading.IsInGameThread() || B1Global.GIsBossRushMode) return;
        SinceLoad(data)?.Items.UnionWith(items);
    }

    private static void ReadUpgrades(CollectionFacts facts)
    {
        var stages = new List<(int Id, int Series, int Level, int Next)>();
        // The final gourd is granted by PlayerBag.HuluUpgradeForTask, not by
        // HuluDesc.NextId. Check both sides of the actual task item at runtime.
        var reward = GameDBRuntime.GetItemDesc(1993);
        foreach (var row in CollectionCatalog.Default.Items)
        {
            if (row.Kind is not (CollectionKind.Wine or CollectionKind.Gourd)) continue;
            int id = row.Family[0];
            if (row.Kind == CollectionKind.Wine)
            {
                if (GameDBRuntime.GetWineDesc(id) is { Series: > 0 } wine && wine.Id == id)
                    stages.Add((id,wine.Series,wine.Level,wine.NextId));
            }
            else if (GameDBRuntime.GetHuluDesc(id) is { Series: > 0 } gourd && gourd.Id == id)
            {
                int next = gourd.NextId;
                if (next == 0 && reward is { Id: 1993, ItemType: ResB1.ItemType.HuluAutoUpgrade, Param2: > 0 } &&
                    reward.Param1 == id) next = reward.Param2;
                stages.Add((id,gourd.Series,gourd.Level,next));
            }
        }
        facts.RecordUpgrades(stages);
    }

    // A single scoped lookup for the active route. Never enumerate the collection on a timer.
    internal static bool Opened(MapObjective chest)
    {
        if (chest.Kind != ObjectiveKind.Chest || StationSearch.Map != chest.Level ||
            B1Global.GIsBossRushMode || Find == null) return false;
        var store = BGU_DataUtil.GetGameInstanceReadonlyData<BIC_PersistentECSData, BIC_PersistentECSData>(GSG.Context);
        var args = new object?[] { chest.Identity, chest.Level, null };
        return store != null && Find.Invoke(store, args) is true &&
            WorldTargetReaderData.Value(args[2], "Guid") is string id && chest.Accepts(chest.Level, id) &&
            WorldTargetReaderData.Value(args[2], "BUCInteractData") is { } state &&
            WorldTargetReaderData.Value(state, "HasInteractUnitStatePersistent") is true &&
            WorldTargetReaderData.Value(state, "InteractUnitStatePersistent") is int value && value == 3;
    }

    public static CollectionFacts? Read(IReadOnlyDictionary<int,string>? discovered = null)
    {
        if (!FThreading.IsInGameThread() || !GSG.IsPlayerReady() ||
            BGWGameInstanceCS.Get(null) is not { IsDestroyed: false, InitGameInstObjDone: true } instance ||
            instance.IsInLoading() || GSG.GamePlayer is not { } player || !player.IsLocalPlayer() ||
            player.RoleData?.RoleCs is not { } role || role.Actor == null) return null;
        var level = GameDBRuntime.FastGetLevelDesc(StationSearch.Map);
        var facts = new CollectionFacts { LevelChapter = level?.IsFormalLevel == ResB1.YesNoType.Yes ? level.LevelChapter : 0 };
        if (role.Actor.Progress is { } progress)
        {
            facts.HaveProgress = true;
            // NewGamePlusClearRoleData resets awards, not permanent unlocks.
            facts.Meditated.UnionWith(progress.AwardMeditationList);
            facts.Learned.UnionWith(progress.SpellList);
            foreach (var spot in progress.MeditationsList) facts.UnlockedMeditations.Add(spot.Id);
        }
        if (role.Bag is { } bag)
        {
            facts.HaveBag = true;
            foreach (var item in bag.ItemList)
                facts.AddStack(item.ItemId, item.Num, item.StoreNum);
            foreach (var item in bag.EquipList)
            {
                facts.AddInstance(item.EquipId);
                facts.History.UnionWith(item.HistoryIdList);
            }
            foreach (var wine in bag.WineList) facts.AddInstance(wine.WineId);
            if (bag.WineList.Count > 0 || bag.EquipList.Count > 0)
            {
                try { ReadUpgrades(facts); }
                catch (Exception error)
                {
                    // Optional historical evidence must not discard a valid current inventory.
                    global::WkAccess.A11y.A11yLog.Warning("[F2] 酒与葫芦升阶记录未确认 " + error.GetType().Name);
                }
            }
            if (bag.SoulSkillList is { } souls)
            {
                foreach (var soul in souls) facts.AddInstance(soul.SoulSkillId);
                facts.HaveSpiritList = true;
            }
            facts.HasSpiritBottle = player.BagHelper?.HaveSoulBottle();
        }
        facts.CanRetrieveSpirits = role.Interaction?.InteractionFuncList?.Contains(15);
        if (!B1Global.GIsBossRushMode && role.Task?.QuestList is { } quests)
        {
            foreach (var task in quests)
            {
                if ((int)task.Stage is not (1 or 2)) continue;
                facts.Quests[task.Id]=(int)task.Stage==2;
                if (task.Id == 4403001) facts.ArmsRewardActivated = true;
                if (task.Id is 4403002 or 4403003) facts.FirstArmsFightEnded = true;
            }
        }
        if (role.Collection?.MonsterCollectionList is { } cards)
            foreach (var card in cards) facts.Cards.Add(card.Id);
        if (role.Shop?.ShopList is { } shops)
            foreach (var shop in shops)
                foreach (var item in shop.ItemList)
                    if (item.StoreNum>=0) facts.Stock[(shop.ShopId,item.Id)] = item.StoreNum;
        if (role.Drop is { } drop)
        {
            foreach (var record in drop.SoulSkillDropList)
                if (record.State == SoulSkillDropStatus.Pending && record.SoulSkillId > 0)
                    facts.PendingSpirits.Add(record.SoulSkillId);
        }
        if (SinceLoad(role) is { } visit)
        {
            visit.Items.UnionWith(facts.History);
            facts.History.UnionWith(visit.Items);
        }
        if (role.Garden is { } garden)
        {
            facts.HaveGarden = true;
            foreach (var crop in garden.CropList) facts.Planted.Add(crop.SeedId);
        }
        var store = BGU_DataUtil.GetGameInstanceReadonlyData<BIC_PersistentECSData, BIC_PersistentECSData>(GSG.Context);
        if (store != null && Find != null)
        {
            var args = new object?[] { null, 0, null };
            foreach (var row in CollectionCatalog.Default.Items)
            {
                if (row.Kind is not (CollectionKind.Chest or CollectionKind.Harvest)) continue;
                args[0] = row.Id;
                args[1] = row.Anchor.MapId;
                args[2] = null;
                if (Find.Invoke(store, args) is not true ||
                    WorldTargetReaderData.Value(args[2], "Guid") is not string id || id != row.Id) continue;
                if (row.Kind == CollectionKind.Harvest)
                {
                    var collected=WorldTargetReaderData.Value(args[2],"BUCCollectionData");
                    if (WorldTargetReaderData.Value(collected,"HasBeCollected") is true &&
                        WorldTargetReaderData.Value(collected,"BeCollected") is bool taken)
                        facts.Harvest[id]=taken;
                    continue;
                }
                if (WorldTargetReaderData.Value(args[2], "BUCInteractData") is not { } state ||
                    WorldTargetReaderData.Value(state, "HasInteractUnitStatePersistent") is not true ||
                    WorldTargetReaderData.Value(state, "InteractUnitStatePersistent") is not int value) continue;
                int group=WorldTargetReaderData.Value(state,"HasActionGroupIDPersistent") is true &&
                    WorldTargetReaderData.Value(state,"ActionGroupIDPersistent") is int number ? number : 0;
                if (row.Flags=="special" && group<=0 && value!=3) continue;
                facts.Containers[row.Id] = CollectState.Container(row.Id, value, group);
            }
            var checkedScenes=new HashSet<string>();
            foreach (var station in StoryCatalog.Default.Stations)
            {
                if (station.Objective is not {Kind:ObjectiveKind.Scene or ObjectiveKind.Bell} scene ||
                    !checkedScenes.Add(scene.Identity)) continue;
                args[0]=scene.Identity;
                args[1]=scene.Level;
                args[2]=null;
                if (Find.Invoke(store,args) is true &&
                    WorldTargetReaderData.Value(args[2],"Guid") is string guid && scene.Accepts(scene.Level,guid) &&
                    WorldTargetReaderData.Value(args[2],"BUCInteractData") is { } state &&
                    WorldTargetReaderData.Value(state,"HasInteractUnitStatePersistent") is true &&
                    WorldTargetReaderData.Value(state,"InteractUnitStatePersistent") is int value && value is 2 or 3)
                    facts.SceneCompleted[guid]=value==3;
            }
        }
        if (!B1Global.GIsBossRushMode)
        {
            if (discovered!=null) facts.Shrines.UnionWith(discovered.Keys);
            ReadWorld(facts);
            facts.EvaluateStory();
        }
        return facts;
    }
}
