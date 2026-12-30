using WkAccess.A11yMod.Assist;
using WkAccess.BM.Battle;
using FormMode = WkAccess.BM.Battle.DaShengMode;

namespace WkAccess.A11yMod;

public static partial class SettingsRegistry
{
    // The original switch covered health and mana only. Never propagate it to the
    // other thirteen entries. Explicit per-resource settings take precedence.
    static void MigrateAssistSettings()
    {
        if (!WkConfig.TryGetBool("battle.lockVitals", out var old)) return;
        foreach (var id in new[] { "battle.lockHealth", "battle.lockMana" })
            if (!WkConfig.Has(id)) CombatAssists.Set(id, old);
    }

    static void RegisterAssists()
    {
        CombatAssists.ResetOptions();
        var protections = new SettingGroup { Name = "无敌模式", HideItemIndex = true };
        var rewards = new SettingGroup { Name = "游戏辅助", HideItemIndex = true };

        SettingDef Toggle(SettingGroup group, string key, string name) =>
            Bool(group, key, name, false, () => CombatAssists.Enabled(key), on => CombatAssists.Set(key, on));

        var names = new[] { "锁血", "锁蓝", "锁气力", "锁神力", "锁棍势", "锁法宝元气", "锁化身元气", "锁葫芦次数" };
        for (int i = 0; i < GuardedGauge.All.Count; ++i)
            Toggle(protections, GuardedGauge.All[i].Key, names[i]);
        Toggle(protections, "battle.keepMedicine", "战斗丹药不消耗");
        Toggle(protections, EffectProtectionRules.Stagger, "永不倒地");
        Toggle(protections, EffectProtectionRules.Banes, "四灾防护");
        Toggle(protections, EffectProtectionRules.Terrain, "环境移动保护");
        Toggle(protections, PerfectDodge.Key, "自动闪避");
        Bool(protections, "battle.noSkillCd", "技能无冷却", false,
            () => SkillCdMonitor.Enabled, SkillCdMonitor.SetEnabled);
        DaShengMode = Bool(protections, "battle.daShengMode", "大圣模式", false,
            () => FormMode.Enabled, FormMode.SetEnabled, FormMode.ApplyFromConfig);
        DaShengMode.VetoSetBool = on => on && !FormMode.CanEnable() ? "大圣模式，关" : null;

        var drops = Toggle(rewards, GameRewards.Drop, "百分百掉落");
        drops.VetoSetBool = on => on && CombatAssists.ExternalDrops ? "检测到外部掉落模组，百分百掉落，关" : null;
        void Multiplier(string key, string label) =>
            Cycle(rewards, key, label, 0, CombatAssists.Rates.Select(n => n + "倍").ToArray(),
                () => CombatAssists.Index(key), i => CombatAssists.SetIndex(key, i));

        Multiplier(GameRewards.Exp, "经验倍率");
        Multiplier(GameRewards.Will, "灵蕴倍率");
        _groups.Add(protections);
        _groups.Add(rewards);
    }
}
