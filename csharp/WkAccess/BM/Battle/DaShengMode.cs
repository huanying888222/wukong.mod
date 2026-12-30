using System.Collections;
using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Assist;
using WkAccess.A11yMod.Patches;

namespace WkAccess.BM.Battle;

// The native component calls IsInHGSLevel for both its talent requirement and
// its elapsed-time branch. Preserve initialization and all original transitions.
public static class DaShengMode
{
    private static volatile bool _enabled;
    private static bool _reported;
    private static readonly int?[] Worn = new int?[5], Equipped = new int?[5];
    private static readonly object?[] Positions = new object?[5];

    public static bool Enabled => _enabled;
    public static void SetEnabled(bool on) => _enabled = on;

    // Loading the preference can precede creation of the pawn. It is checked
    // against the actual component and equipment every time the gate is used.
    public static void ApplyFromConfig(bool on) => _enabled = on;

    public static void Stop()
    {
        _enabled = _reported = false;
        DaShengModeGate.Reset();
    }

    internal static bool CanEnable(BUS_QiTianDaShengComp? component = null)
    {
        if (!DaShengModeGate.Installed || !FThreading.IsInGameThread()) return false;
        try
        {
            if (CombatAssists.Controlled() is not { } pawn ||
                component != null && !ReferenceEquals(pawn, component.GetOwner()) ||
                pawn.PlayerState is not { IsDestroyed: false } player ||
                BGU_DataUtil.GetReadOnlyData<BPC_TransData>(player)?.GetIsTrans() != false ||
                BGU_DataUtil.GetReadOnlyData<BUC_QiTianDaShengData>(pawn) is not { HasValidDescInfo: true } data ||
                component != null && !ReferenceEquals(DaShengModeGate.Data(component), data) ||
                data.bIsBanTrans2DaSheng ||
                BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SimpleStateData>(pawn) is not { } states ||
                states.HasSimpleState(EBGUSimpleState.BanTrans2DaSheng) ||
                states.HasSimpleState(EBGUSimpleState.PlayerInSeq)) return false;
            return MatchesEquipment(pawn, data);
        }
        catch (Exception error)
        {
            CombatAssists.Fault("dasheng.check", error);
            return false;
        }
    }

    private static bool MatchesEquipment(APawn pawn, BUC_QiTianDaShengData data)
    {
        if (GSG.GamePlayer?.RoleData?.RoleCs?.Actor?.Wear?.EquipList is not { } wear ||
            CombatAssists.Value(BGU_DataUtil.GetReadOnlyData<BUC_EquipData>(pawn), "SelfEquipMap") is not IDictionary actual)
            return false;
        Array.Clear(Worn, 0, Worn.Length);
        // EquipPosition is defined in the game database. Use the boxed native
        // value as a dictionary key, so a changed enum type safely fails closed.
        foreach (var item in wear)
        {
            if (CombatAssists.Value(item, "Position") is not { } key) return false;
            int position = Convert.ToInt32(key);
            int i = position == 5 ? 4 : position;
            if (i < 0 || i >= Worn.Length || DaShengGear.Position(i) != position) continue;
            if (Worn[i].HasValue || item.Uid == 0) return false;
            Worn[i] = item.Id;
            Positions[i] = key;
        }
        for (int i = 0; i < Worn.Length; ++i)
        {
            if (!Worn[i].HasValue || Positions[i] is not { } key || actual[key] is not int id) return false;
            Equipped[i] = id;
        }
        return DaShengGear.Missing(data.RelatedEquipIDList, Worn, Equipped) == 0;
    }

    internal static void NotePatchHit()
    {
        if (_reported) return;
        _reported = true;
        A11yLog.Info("[DaSheng] Native equipment-only branch selected outside HGS.");
    }
}
