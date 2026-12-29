using System.Reflection;
using WkAccess.A11y;

namespace WkAccess.BM.UI;

/// <summary>
/// 键盘 L 和手柄 L3 共用的披挂属性列表。打开时只保留本次面板文字，
/// 翻阅时不再访问游戏，关闭后不保留文字、页面或角色引用。
/// </summary>
public static class PlayerAttrMenu
{
    static string[] _lines = Array.Empty<string>();
    public static bool IsOpen => _lines.Length != 0;
    static int _sel;
    const int DebounceMs = 300;
    static int _lastToggleTick = unchecked(Environment.TickCount - DebounceMs);

    public static bool IsEquipContext()
        => BagTabAnnouncer.CurrentTabType == ERoleUIType.Equip && GameState.IsEquipPageShowing;

    public static void Toggle()
    {
        try
        {
            int now = Environment.TickCount;
            if (unchecked((uint)(now - _lastToggleTick)) < DebounceMs) return;
            _lastToggleTick = now;

            if (IsOpen)
            {
                Reset();
                Speak("已关闭");
                return;
            }
            if (!IsEquipContext()) return;

            var page = GSG.UIMgr?.GetStackTopUIPage();
            if (page == null) return;
            // 武器更换也有自己的属性面板。真正铸造、弹窗及其他页面不读底下的披挂页。
            if (page.GetType().Name != "UIEquipMain" &&
                !(page is UIWeaponBuild && Field(page, "DataStore") is DSWeaponBuild ds && ds.IsInRole))
                return;

            var panel = Field(page, "RoleAttr");
            var lines = panel == null ? null : Capture(panel);
            if (lines == null)
            {
                A11yLog.Warning("[PlayerAttrMenu] 当前披挂面板尚无可读属性");
                Speak("玩家属性，无法读取");
                return;
            }

            _sel = 0;
            _lines = lines;
            A11yLog.Info($"[PlayerAttrMenu] 玩家属性菜单打开（共{lines.Length}项，来源={page.GetType().Name}面板）");
            Speak($"玩家属性，共{lines.Length}项，{lines[0]}");
        }
        catch (Exception ex)
        {
            Reset();
            A11yLog.Error($"[PlayerAttrMenu] 打开异常: {ex.Message}");
            Speak("玩家属性，无法读取");
        }
    }

    public static void OnUp() => Move(-1);
    public static void OnDown() => Move(1);

    static void Move(int step)
    {
        var lines = _lines;
        if (lines.Length == 0) return;
        _sel = (_sel + step + lines.Length) % lines.Length;
        Speak(lines[_sel]);
    }

    static void Reset()
    {
        _lines = Array.Empty<string>();
        _sel = 0;
    }

    public static void Close()
    {
        if (!IsOpen) return;
        Reset();
        A11yLog.Info("[PlayerAttrMenu] 离开披挂页，菜单自动关闭");
    }

    // UIEquipMain 和 VIRoleAttrV2 是游戏内部类型。直接从本页已绑定的行取文本，
    // 避免全页按控件名查找时误中另一行、详情对比栏或其他页面的同名控件。
    static object? Field(object owner, string name)
        => owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(owner);

    static string? ReadText(object owner, string name)
    {
        try
        {
            if (Field(owner, name) is not UTextBlock text || text.IsDestroyed || !text.IsValidLowLevel())
                return null;
            var value = text.GetText()?.ToString()?.Trim();
            return string.IsNullOrEmpty(value) || value == "Text Block" ? null : value;
        }
        catch { return null; }
    }

    static string[]? Capture(object panel)
    {
        bool expanded = (Field(panel, "RoleMainDStore") as DSRoleMain)?.ShowComplexAttr.Value == true;
        var full = Field(panel, "RoleAttrComplexDic") as Dictionary<DSAttr, VIAttrV2>;
        var visible = expanded ? full : Field(panel, "RoleAttrDic") as Dictionary<DSAttr, VIAttrV2>;
        var values = new Dictionary<EBGUAttrFloat, string>();

        void Collect(Dictionary<DSAttr, VIAttrV2>? rows, bool resistancesOnly)
        {
            if (rows == null) return;
            foreach (var row in rows)
            {
                var key = row.Key.EffectAttrType.Value;
                if (resistancesOnly && !DSRoleAttrV2.IsOnlyShowComplexAttr(key)) continue;
                // TxtOtherNum 是面板主数字，已包含百分号和游戏的取整。TxtOtherChange 仅为试穿差值。
                var text = ReadText(row.Value, "TxtOtherNum");
                if (text != null) values[key] = text;
            }
        }

        Collect(visible, false);
        // 折叠时四灾耐性只在已绑定的展开栏中。无需替玩家切换面板。
        if (!expanded) Collect(full, true);
        if (values.Count == 0) return null;

        const string missing = "无法读取";
        string Value(EBGUAttrFloat key) => values.TryGetValue(key, out var text) ? text : missing;
        string level = ReadText(panel, expanded ? "TxtLevelUnfold" : "TxtLevel") ?? missing;
        string? xp = ReadText(panel, "TxtExpNow");
        string? total = ReadText(panel, "TxtExpTotal");
        string experience = xp == null ? missing : total == null ? xp : $"{xp}，总{total}";

        return new[]
        {
            $"灵蕴：{ReadMoney()}",
            $"等级，{level}",
            $"经验，{experience}",
            "基础属性",
            $"生命，{Value(EBGUAttrFloat.HpMax)}",
            $"法力，{Value(EBGUAttrFloat.MpMax)}",
            $"气力，{Value(EBGUAttrFloat.StaminaMax)}",
            $"攻击，{Value(EBGUAttrFloat.Atk)}",
            $"防御，{Value(EBGUAttrFloat.Def)}",
            $"气力恢复，{Value(EBGUAttrFloat.StaminaRecover)}",
            $"暴击率，{Value(EBGUAttrFloat.CritRate)}",
            $"暴击伤害，{Value(EBGUAttrFloat.CritMultiplier)}",
            $"伤害加成，{Value(EBGUAttrFloat.DmgAddition)}",
            $"伤害减免，{Value(EBGUAttrFloat.DmgDef)}",
            "四灾耐性",
            $"寒冻耐性，{Value(EBGUAttrFloat.FreezeDef)}",
            $"火焚耐性，{Value(EBGUAttrFloat.BurnDef)}",
            $"毒伤耐性，{Value(EBGUAttrFloat.PoisonDef)}",
            $"雷蛰耐性，{Value(EBGUAttrFloat.ThunderDef)}",
        };
    }

    // 灵蕴是原有的额外余额项，不在属性面板中，同样只在打开时读一次。
    static string ReadMoney()
    {
        try
        {
            var bag = GSG.GamePlayer?.BagHelper;
            if (bag != null)
            {
                long money = bag.GetBagMoneyNum(ResB1.MoneyType.Spirit);
                if (money >= 0) return money.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        catch { }
        return "无法读取";
    }

    static void Speak(string text)
    {
        try { A11yTolk.Speak(text, interrupt: true); }
        catch (Exception ex) { A11yLog.Error($"[PlayerAttrMenu] 播报异常: {ex.Message}"); }
    }
}
