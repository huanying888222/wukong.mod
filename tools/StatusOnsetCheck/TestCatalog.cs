using System.Collections.Generic;
using BtlShare;

internal static class TestCatalog
{
    // 以下是行为替身专用的行号，不对应任何游戏 BuffID，禁止拿来回填生产名单。
    internal const int VoiceA = 710101;
    internal const int VoiceB = 710102;
    internal const int VoiceFallback = 710103;
    internal const int GoldA = 710201;
    internal const int GoldB = 710202;
    internal const int LavaA = 710301;
    internal const int LavaB = 710302;
    internal const int UnrelatedHp = 710901;
    internal const int UnrelatedSurface = 710902;
    internal const int ImmuneVoice = 710903;
    internal const int PositiveVoice = 710904;
    internal const int Garbled = 710905;

    static FUStBuffEffectAttr Attr(EBGUAttrFloat stat, float amount)
    {
        var e = new FUStBuffEffectAttr { EffectType = EBuffAndSkillEffectType.AddAttr };
        e.EffectParams.Add((int)stat);
        e.EffectParamsFloat.Add(amount);
        return e;
    }

    static FUStBuffEffectAttr Restrict()
    {
        var e = new FUStBuffEffectAttr { EffectType = EBuffAndSkillEffectType.SetSimpleState };
        e.EffectParams.Add((int)EBGUSimpleState.IgnoreUnitTransSkill);
        return e;
    }

    static FUStBuffDesc Row(int id, string tip, EBuffAndSkillEffectCategory category, params FUStBuffEffectAttr[] effects)
    {
        var row = new FUStBuffDesc { ID = id, BuffTips = tip, BuffCategory = category };
        row.BuffEffects.AddRange(effects);
        return row;
    }

    internal static void AddRows(Simulation sim)
    {
        var rows = sim.Rows;
        rows[VoiceA] = Row(VoiceA, "<color=#E0C060>魔音贯耳</color>：生命上限逐渐降低，攻击力提升，无法变身。",
            EBuffAndSkillEffectCategory.Negative, Attr(EBGUAttrFloat.HpMaxMul, -0.30f), Attr(EBGUAttrFloat.AtkMul, 0.25f), Restrict());
        rows[VoiceB] = Row(VoiceB, "魔音入耳：生命上限逐渐降低，无法变身。",
            EBuffAndSkillEffectCategory.Negative, Attr(EBGUAttrFloat.HpMaxMul, -0.20f), Restrict());
        rows[VoiceFallback] = Row(VoiceFallback, "怪异低语：魔音干扰，生命上限逐渐降低，攻击力提升，无法变身。",
            EBuffAndSkillEffectCategory.Negative, Attr(EBGUAttrFloat.HpMaxMul, -0.25f), Attr(EBGUAttrFloat.AtkMul, 0.20f), Restrict());
        rows[GoldA] = Row(GoldA, "<color=#FFD700>金光阵</color>：气力上限降低一半，无法变身。",
            EBuffAndSkillEffectCategory.Negative, Attr(EBGUAttrFloat.StaminaMaxMul, -0.50f), Restrict());
        rows[GoldB] = Row(GoldB, "金光阵（压制）使气力上限减半，无法变身。",
            EBuffAndSkillEffectCategory.Negative, Attr(EBGUAttrFloat.StaminaMaxMul, -0.50f), Restrict());
        rows[LavaA] = Row(LavaA, "熔岩灼伤：持续损耗生命。", EBuffAndSkillEffectCategory.Negative);
        rows[LavaB] = Row(LavaB, "受熔岩灼伤影响：持续受到伤害。", EBuffAndSkillEffectCategory.Negative);
        rows[UnrelatedHp] = Row(UnrelatedHp, "气血翻涌：生命上限降低，攻击力提升，无法变身。",
            EBuffAndSkillEffectCategory.Negative, Attr(EBGUAttrFloat.HpMaxMul, -0.20f), Attr(EBGUAttrFloat.AtkMul, 0.20f), Restrict());
        rows[UnrelatedSurface] = Row(UnrelatedSurface, "瘴气侵蚀：持续损失生命。", EBuffAndSkillEffectCategory.Negative);
        rows[ImmuneVoice] = Row(ImmuneVoice, "免疫魔音：本次效果没有生效。", EBuffAndSkillEffectCategory.Neutral);
        rows[PositiveVoice] = Row(PositiveVoice, "魔音庇佑：生命上限提升，可抵御魔音。",
            EBuffAndSkillEffectCategory.Positive, Attr(EBGUAttrFloat.HpMaxMul, 0.20f));
        rows[Garbled] = Row(Garbled, "状态提示。", EBuffAndSkillEffectCategory.Negative);
    }
}
