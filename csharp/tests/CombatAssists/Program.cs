using WkAccess.A11yMod;
using WkAccess.A11yMod.Assist;
using static WkAccess.A11yMod.Assist.EffectProtectionRules;

internal static class Program
{
    private static int _count;
    private static void Require(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException(label);
        ++_count;
    }

    private static void Main()
    {
        Resources();
        Medicine();
        Effects();
        Equipment();
        AwardsAndDodges();
        Console.WriteLine($"Combat assist rules passed {_count} assertions");
    }

    private static void Resources()
    {
        var gauges = GuardedGauge.All;
        Require(gauges.Count == 8 && gauges.Select(g => g.Key).Distinct().Count() == 8 &&
            gauges.Select(g => g.Lock).Distinct().Count() == 8, "independent gauge switches");
        foreach (var gauge in gauges)
        {
            var debit = gauge.Lock == ResourceLock.GourdUses ? ResourceChange.DrinkGourd : ResourceChange.SkillCost;
            float Check(ResourceLock enabled, ResourceChange change, float maximum = 100) =>
                gauge.BeforeDebit(enabled, change, 75, 60, maximum);
            Require(Check(gauge.Lock, debit) == (gauge.Lock == ResourceLock.Focus ? 75 : 100), gauge.Key);
            Require(Check(ResourceLock.None, debit) == 60 && Check(gauge.Lock, debit, 0) == 60, "disabled or invalid");
            foreach (var change in new[] { ResourceChange.Scripted, ResourceChange.DeathZone, ResourceChange.FallTimeout,
                ResourceChange.EndTransformation, ResourceChange.Unknown })
                Require(Check(gauge.Lock, change) == 60, "native action overridden");
        }
        var health = gauges.Single(g => g.Lock == ResourceLock.Health);
        Require(health.BeforeDebit(ResourceLock.Health, ResourceChange.Hit, 0, -10, 75) == -10, "dead pawn revived");
        Require(GuardedGauge.FocusLimit(new PlayerMeter(10, 600), 400) == 400 &&
            GuardedGauge.FocusLimit(new PlayerMeter(10, 600), float.NaN) == 0, "focus cap");
    }

    private static void Equipment()
    {
        int[] required = { 12001, 12002, 12003, 12004, 15002 };
        int?[] worn = required.Cast<int?>().ToArray(), live = (int?[])worn.Clone();
        Require(DaShengGear.Position(4) == 5 && DaShengGear.Missing(required, worn, live) == 0, "full gear");
        for (int i = 0; i < required.Length; ++i)
        {
            live[i] = null;
            Require(DaShengGear.Missing(required, worn, live) == null, "equipped and live differ");
            live[i] = worn[i] = 10101;
            Require(DaShengGear.Missing(required, worn, live) == (1 << i), "wrong rarity");
            live[i] = worn[i] = required[i];
        }
        Require(DaShengGear.Missing(new[] { 12001, 12002, 12003, 12004, 15001 }, worn, live) == null, "changed game table");
    }

    private static void Effects()
    {
        var selected = new ProtectionOptions();
        Require(Hit("NormalStiff", true, false) == PlayerEffect.Stagger, "normal attack");
        Require(Hit("FightBack", true, false) == PlayerEffect.Unknown &&
            Hit("FrozenBreak", true, false) == PlayerEffect.Unknown &&
            Hit(null, true, false) == PlayerEffect.Unknown &&
            Hit("NormalStiff", false, false) == PlayerEffect.Unknown &&
            Hit("NormalStiff", true, true) == PlayerEffect.Unknown, "special hit or non-combat damage");
        for (int bits = 0; bits < 128; bits++)
        {
            bool Flag(int index) => (bits & (1 << index)) != 0;
            var effect = Grab(Flag(0), Flag(1), Flag(2), Flag(3), Flag(4) ? 17 : 0, Flag(5), Flag(6));
            Require(effect == (bits == 127 ? PlayerEffect.EnemyGrabPreCheck : PlayerEffect.Unknown),
                "unverified sync detection " + bits);
        }
        Require(Grab(true, true, true, true, -1, true, true) == PlayerEffect.Unknown, "invalid skill");
        Require(Bane(AilmentKind.Freeze) == PlayerEffect.Freeze && Bane(AilmentKind.Burn) == PlayerEffect.Burn &&
            Bane(AilmentKind.Poison) == PlayerEffect.Poison && Bane(AilmentKind.Thunder) == PlayerEffect.Thunder,
            "four bane handlers");
        foreach (int id in new[] { -1, 0, 5, 6, 7, 99 })
            Require(Bane((AilmentKind)id) == PlayerEffect.Unknown, "non-bane " + id);
        Require(Movement("get_bImmuneHardMovingWindy") == PlayerEffect.Wind &&
            Movement("get_bImmuneHardMovingMuddy") == PlayerEffect.Mud &&
            Movement("get_bImmuneHardMovingSpiderSilky") == PlayerEffect.SpiderSilk, "terrain checks");
        foreach (string name in new[] { "get_bImmuneHardMovingFrozen", "get_bImmuneHardMovingAll",
                     "get_bWindyHardMoving", "set_bImmuneHardMovingWindy", "get_bImmuneHardMovingOther" })
            Require(Movement(name) == PlayerEffect.Unknown, name);

        // Include successive changes without a restart. The native branch wins immediately
        // for a different pawn, a scripted event or an unverified caster.
        for (int i = 0; i <= 8; i++)
        {
            selected.Set(Stagger, (i & 1) != 0);
            selected.Set(Banes, (i & 2) != 0);
            selected.Set(Terrain, (i & 4) != 0);
            foreach (var effect in new[] { PlayerEffect.Stagger, PlayerEffect.Launch, PlayerEffect.Knockdown,
                         PlayerEffect.Knockback, PlayerEffect.EnemyGrabPreCheck, PlayerEffect.EnemyImmobilize })
            {
                Require(Prevent(selected, effect, true, false, true) == ((i & 1) != 0), "enemy " + effect);
                Require(!Prevent(selected, effect, true, false) && !Prevent(selected, effect, true, true, true) &&
                    !Prevent(selected, effect, false, false, true), "ineligible caster or victim " + effect);
            }
            foreach (var effect in new[] { PlayerEffect.Freeze, PlayerEffect.Burn, PlayerEffect.Poison, PlayerEffect.Thunder,
                         PlayerEffect.Wind, PlayerEffect.Mud, PlayerEffect.SpiderSilk })
            {
                bool movement = effect is PlayerEffect.Wind or PlayerEffect.Mud or PlayerEffect.SpiderSilk;
                Require(Prevent(selected, effect, true, false) == ((i & (movement ? 4 : 2)) != 0), "selection " + effect);
                Require(!Prevent(selected, effect, false, false) && !Prevent(selected, effect, true, true), "scope " + effect);
            }
            foreach (var effect in new[] { PlayerEffect.ForcedSync, PlayerEffect.SyncAlreadyStarted,
                         PlayerEffect.Interaction, PlayerEffect.Unknown })
                Require(!Prevent(selected, effect, true, false, true), "unsupported " + effect);
        }
    }

    private static void Medicine()
    {
        var receipt = new MedicineReceipt();
        var player = new object();
        var channel = new object();
        bool Capture(ulong transaction = 31) => receipt.Capture(player, channel, transaction, 1600, 2, 1500);
        bool Take(long now = 1600, int id = 1600, int count = 2) =>
            receipt.Take(player, channel, 31, id, count, now);
        Require(!Take() && !Capture(0) && !Take(), "missing request id granted an item");
        Require(Capture() && !receipt.Take(new object(), channel, 31, 1600, 2, 1505) &&
            !receipt.Take(player, new object(), 31, 1600, 2, 1510) &&
            !receipt.Take(player, channel, 32, 1600, 2, 1515) && receipt.Pending &&
            Take(11499) && !receipt.Pending && !Take(11499),
            "wrong player, unrelated transaction or duplicate receipt");
        Require(Capture() && !Take(11500) && !Take() && Capture() && !Take(1499),
            "expired or reversed time");
        Require(Capture() && !Take(id: 1601) && !receipt.Pending && !Take() &&
            Capture() && !Take(count: 1) && !receipt.Pending && !Take(),
            "item or inventory changed while awaiting request");
        Require(Capture() && Capture(32) && !Take(), "replaced use");
        Require(Capture(), "valid transaction");
        receipt.Clear();
        Require(!Take(), "previous scene or disabled option retained pending receipt");
        var original = new object();
        var clone = new object();
        Require(MedicineReceipt.MatchesDebit(31, 31, original, clone, 2, 2, 1, false) &&
            !MedicineReceipt.MatchesDebit(31, 31, original, original, 2, 2, 1, false) &&
            !MedicineReceipt.MatchesDebit(31, 32, original, clone, 2, 2, 1, false) &&
            !MedicineReceipt.MatchesDebit(31, 31, original, clone, 2, 2, 1, true) &&
            !MedicineReceipt.MatchesDebit(31, 31, original, clone, 2, 1, 1, false) &&
            !MedicineReceipt.MatchesDebit(31, 31, original, clone, 2, 2, 2, false),
            "wrong transaction copy or non-use debit accepted");
    }

    private static void AwardsAndDodges()
    {
        Require(GameAssistRules.Matches(8101,6012,3,500,500,1,1,1) &&
            GameAssistRules.Matches(92081,16037,3,360,0,1,1,1) &&
            GameAssistRules.Matches(952042,3003,0,10000,500,1,1,1),"native random drop modes");
        Require(!GameAssistRules.Matches(8101,6012,1,500,500,1,1,1) &&
            !GameAssistRules.Matches(8101,6012,3,500,500,1,2,1) &&
            !GameAssistRules.Matches(8101,6012,3,500,500,1,1,2) &&
            !GameAssistRules.Matches(8101,6013,3,500,500,1,1,1) &&
            !GameAssistRules.Matches(8101,6012,3,500,400,1,1,1) &&
            !GameAssistRules.Matches(51061,3953,0,10000,1800,1,1,1),"changed / added drop pool");
        foreach(int exp in new[]{1,2,3,5,10})
        foreach(int will in new[]{1,2,3,5,10})
        {
            int Scale(int id,int n)=>GameAssistRules.Scale(id,n,87,90,exp,will);
            Require(Scale(87,127)==exp*127 && Scale(90,511)==will*511 && Scale(11,7)==7 &&
                Scale(87,0)==0 && Scale(90,-1)==-1 && Scale(90,int.MaxValue)==int.MaxValue,"scaled unrelated reward");
        }
        Require(GameAssistRules.Scale(1,10,1,1,5,10)==10 && GameAssistRules.Scale(1,2,1,2,4,3)==2,"bad reward identity");
    }
}
