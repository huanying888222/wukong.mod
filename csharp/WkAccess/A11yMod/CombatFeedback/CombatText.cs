using WkAccess.A11y;

namespace WkAccess.A11yMod;

// Shared combat wording. Gameplay callbacks only supply verified values.
internal static class CombatText
{
    public static readonly IReadOnlyDictionary<string,string> Labels = new Dictionary<string,string>
    {
        ["challenge.warning"] = "时间将尽",
        ["challenge.remaining"] = "剩余{0}",
        ["part.leftHand"] = "左手",
        ["part.rightHand"] = "右手",
        ["part.leftFoot"] = "左脚",
        ["part.rightFoot"] = "右脚",
        ["part.head"] = "头部",
        ["part.body"] = "身体",
        ["part.neck"] = "颈部",
        ["part.tail"] = "尾巴",
        ["part.main"] = "主锁点",
        ["part.bone"] = "骨头",
        ["part.hand"] = "手",
        ["part.blade"] = "兵刃",
        ["part.umbrella"] = "伞",
        ["part.other"] = "其他锁点",
        ["part.crystal.left"] = "左手水晶",
        ["part.pot"] = "香炉",
        ["part.horn"] = "犀牛角",
        ["part.arms"] = "副手",
        ["part.numbered"] = "{0}{1}",
        ["part.remaining"] = "{0}；{1}%",
        ["ailment.Freeze"] = "寒冻",
        ["ailment.Burn"] = "火焚",
        ["ailment.Poison"] = "毒伤",
        ["ailment.Thunder"] = "雷蛰",
        ["ailment.timed"] = "{0}；剩余{1}秒",
        ["ailment.brief"] = "{0}；不足1秒",
        ["ailment.Pagoda"] = "魔音",
        ["ailment.GoldenField"] = "金光阵",
        ["ailment.Lava"] = "熔岩灼伤",
        ["part.leftPincer"] = "左前钳",
        ["part.rightPincer"] = "右前钳",
        ["ailment.Yin"] = "阴异常",
        ["ailment.Yang"] = "阳异常",
        ["ability.remaining"] = "葫芦{0}次",
        ["player.Health"] = "生命",
        ["player.Mana"] = "法力",
        ["player.Stamina"] = "气力",
        ["player.Might"] = "神力",
        ["player.VesselEnergy"] = "法宝元气",
        ["player.SpiritEnergy"] = "化身元气",
        ["speech.fieldSeparator"] = "；",
        ["player.ratio"] = "{0}{1}/{2}",
        ["player.level"] = "棍势{0}段",
        ["enemy.health"] = "生命{0}%",
        ["enemy.shield"] = "护盾{0}%",
        ["enemy.distance"] = "{0}米",
        ["lock.cancel"] = "取消锁定",
        ["lock.start"] = "锁定，{0}",
    };

    public static string Format(string key, params object[] values) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, Labels[key], values);

    public static void Fault(string source, Exception error) =>
        A11yLog.Warning($"[CombatFeedback] {source}: {error.GetBaseException().Message}");
}
