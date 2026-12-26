using System.Collections.Generic;
using b1;
using BtlShare;
using WkAccess.A11y;
using WkAccess.BM.Battle;
using SpecialKind = WkAccess.BM.Battle.StatusOnset.SpecialKind;

namespace WkAccess.A11yMod;

/// <summary>每次绑定玩家各创建一份。已有状态只登记，最后一个同类效果消失后才能再报。</summary>
internal sealed class StatusOnsetPolicy : StatusOnset.IListener
{
    readonly HashSet<EAbnormalStateType> _activeAbnormal = new();
    readonly Dictionary<int, SpecialKind> _activeSpecial = new();

    public void Abnormal(EAbnormalStateType type, bool present, bool baseline)
    {
        if (!present)
        {
            _activeAbnormal.Remove(type);
            return;
        }
        if (!_activeAbnormal.Add(type) || baseline) return;
        switch (type)
        {
            case EAbnormalStateType.Abnormal_Poison: Announce("中毒"); break;
            case EAbnormalStateType.Abnormal_Burn: Announce("着火"); break;
            case EAbnormalStateType.Abnormal_Freeze: Announce("冰冻"); break;
            case EAbnormalStateType.Abnormal_Thunder: Announce("雷蛰"); break;
        }
    }

    public void Added(int id, SpecialKind kind, bool baseline)
    {
        bool alreadyActive = _activeSpecial.ContainsValue(kind);
        _activeSpecial[id] = kind;
        if (baseline || alreadyActive) return;
        switch (kind)
        {
            case SpecialKind.Voice: Announce("魔音"); break;
            case SpecialKind.Gold: Announce("金光阵"); break;
            case SpecialKind.Lava: Announce("熔岩灼伤"); break;
        }
    }

    public void Removed(int id) => _activeSpecial.Remove(id);
    public void Cleared() => _activeSpecial.Clear();

    static void Announce(string name) => A11yTolk.Speak(name, interrupt: true);
}
