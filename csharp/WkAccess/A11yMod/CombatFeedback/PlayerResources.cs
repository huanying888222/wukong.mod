namespace WkAccess.A11yMod;

public enum PlayerResource { Health, Mana, Stamina, Might, VesselEnergy, SpiritEnergy }

// A zero-filled ECS container is not a known resource until its matching limit is available.
public readonly struct PlayerMeter
{
    public float Value { get; }
    public float Limit { get; }
    public bool Valid => Limit > 0;

    public PlayerMeter(float? current, float? limit)
    {
        this = default;
        if (current is float n && limit is float max && max > 0 && max < float.PositiveInfinity &&
            n >= 0 && n <= max) (Value, Limit) = (n, max);
    }

    // Build 21393610. These pairs are registered together by BUC_AttrContainer.InitMinmaxGroup.
    public static PlayerMeter Read(PlayerResource resource, Func<int, float?> value) => resource switch
    {
        PlayerResource.Health       => new(value(151), value(1)),
        PlayerResource.Mana         => new(value(152), value(2)),
        PlayerResource.Stamina      => new(value(158), value(8)),
        PlayerResource.Might        => new(value(188), value(11)),
        PlayerResource.VesselEnergy => new(value(201), value(16)),
        PlayerResource.SpiritEnergy => new(value(202), value(17)),
        _ => default
    };
}

internal enum PlayerStatusGroup { Main, Stamina, Equipment }

internal static class PlayerSummary
{
    internal static string Compose(PlayerStatusGroup group, Func<int,float?> Value, int? focus = null,
        string status = "", string? challenge = null, bool vessel = false, bool spirit = false)
    {
        var fields = new List<string>(6);
        void Add(PlayerResource resource)
        {
            var meter = PlayerMeter.Read(resource, Value);
            if (meter.Valid) fields.Add(CombatText.Format("player.ratio",
                CombatText.Labels["player." + resource], meter.Value, meter.Limit));
        }
        switch (group)
        {
            case PlayerStatusGroup.Main:
                Add(PlayerResource.Health);
                Add(PlayerResource.Mana);
                if (focus is >= 0) fields.Add(CombatText.Format("player.level", focus.Value));
                var drink = new PlayerMeter(Value(186), Value(36));
                if (drink.Valid) fields.Add(CombatText.Format("ability.remaining", (int)drink.Value));
                if (status.Length != 0) fields.Add(status);
                if (challenge is { Length: > 0 } time)
                    fields.Add(CombatText.Format("challenge.remaining", time));
                break;
            case PlayerStatusGroup.Stamina:
                Add(PlayerResource.Stamina);
                Add(PlayerResource.Might);
                break;
            case PlayerStatusGroup.Equipment:
                if (vessel)
                    Add(PlayerResource.VesselEnergy);
                if (spirit)
                    Add(PlayerResource.SpiritEnergy);
                break;
        }
        return string.Join(CombatText.Labels["speech.fieldSeparator"], fields);
    }

    /// <summary>面前 InteractGuardRadiusM 内是否有可交互物（X 键交互守卫）。
    /// 2026-08-11：改用游戏维护的交互列表（InteractTracker，补丁每帧同步，免全量世界枚举
    /// 大场景按 X 卡顿），距离含 Z 分量（垂直落差大不算"面前"，原 2D 距离会误判崖下交互物）。</summary>
}
