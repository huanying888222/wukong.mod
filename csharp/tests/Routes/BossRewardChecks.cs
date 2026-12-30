using System;
using System.Linq;
using WkAccess.Core.Exploration;
using WkAccess.Core.Input;
using static WkAccess.Core.Input.RouteAction;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class BossRewardChecks
{
    public static void Run()
    {
        var labels = ReaderChecks.Labels;
        var catalog = CollectionCatalog.Default;
        CollectionItem Find(string key) => catalog.Items.Single(x => x.Key == "collection:" + key);
        var captain = Find("Spirit:8036");
        var prince = Find("Spirit:8063");
        var arms = Find("Gear:17009");
        Require(captain.Anchor.Objective?.VigourDropId == 401501 &&
            Find("Spirit:8037").Anchor.Objective?.VigourDropId == 400301 &&
            prince.Anchor.Objective?.Accepts(20, 202501) == true &&
            !prince.Anchor.Objective.Accepts(20, 202401), "prince navigation selected the king");
        var facts = new CollectionFacts { HaveBag = true, HaveSpiritList = true };
        Require(!facts.Inspect(captain).Known && facts.Inspect(captain).Done == false, "empty spirit book revealed names");
        facts.PendingSpirits.Add(8036);
        Require(facts.Inspect(captain) is { Known: true, Done: false } && facts.HasPendingDrop(captain) &&
            !facts.HasPendingDrop(prince), "unclaimed spirit silently completed");
        var book = new CollectionBook(labels);
        string Press(RouteAction key)
        {
            var line = book.Handle(key, out var request);
            Require(request == null, "pending or missed reward started a route");
            return line ?? "";
        }
        string Row(CollectionItem item)
        {
            book.Update(facts);
            return CollectionChecks.OpenItem(book, item, facts.Inspect(item).Done == true);
        }
        facts.HasSpiritBottle = false;
        Require(Row(captain).Contains("蛇径") && Press(Confirm) == labels["collect.spiritBottle"], "missing bottle");
        facts.HasSpiritBottle = true;
        Require(Row(captain).Contains("现场") && Press(Confirm) == labels["collect.spiritWaiting"], "locked shrine action");
        facts.CanRetrieveSpirits = true;
        Require(Row(captain).Contains("拾遗") && Press(Confirm) == labels["collect.spiritPending"] &&
            Press(Confirm) == labels["collect.spiritPending"], "pending spirit sent to dead actor");
        facts.AddInstance(8536);
        Require(facts.Inspect(captain).Done == true && facts.HasPendingDrop(captain) &&
            Row(captain).Contains("另有待领取"), "upgraded spirit ownership not authoritative");
        Require(!Row(prince).Contains("沙国王") && Press(Details).Contains(labels["collect.princeOrder"]) &&
            !Press(Confirm).Contains("沙国王"), "kill order should only be read on request");
        Require(Row(arms).Contains("四条背臂"), "armguard condition missing");
        facts.FirstArmsFightEnded = true;
        Require(Row(arms).Contains("再战无法补拿") && Press(Confirm) == labels["collect.armMissed"], "second fight offered");
        facts.ArmsRewardActivated = true;
        Require(!facts.MissedArmguard(arms) && facts.Inspect(arms).Done != true &&
            Row(arms).Contains("核对") && Press(Confirm) == labels["collect.armVerify"], "quest activation counted as an item");
        facts.AddInstance(17009);
        Require(facts.Inspect(arms).Done == true, "earned armguard not counted");
    }
}
