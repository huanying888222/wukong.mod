using UnrealEngine.InputCore;
using WkAccess.A11y;

namespace WkAccess.A11yMod;

/// <summary>Read existing bindings for legacy actions. All edits go through the native settings host.</summary>
internal static class KeyConfig
{
    const string Prefix = "key.";

    /// <summary>启动时把文件里的改键值贴回表里（没改过的条目保持出厂默认）。
    /// <b>只贴"玩家可改"的那些条目</b>：`J`/`K` 这类固定键位在旧配置里可能留着玩家当年改过的值
    /// （2026-10-11 之前它们在界面里是可改的），一律忽略、按出厂键跑（用户要求：以后固定 J/K）。</summary>
    public static void Apply()
    {
        int changed = 0, ignored = 0;
        foreach (var e in KeyTable.Entries)
        {
            try
            {
                if (!WkConfig.TryGetString(Prefix + e.Id, out var name)) continue;   // 没改过：用默认
                if (!e.PlayerEditable)
                {
                    // 固定键位不吃配置：留着那几条旧记录只会让人以为"改过"，下次保存/恢复默认时清掉
                    ignored++;
                    continue;
                }
                var key = KeyTable.KeyFromName(name);
                if (key == null)
                {
                    A11yLog.Warning($"[键位表] 配置里的键名认不出（{e.Id} = \"{name}\"），这一条回默认");
                    continue;
                }
                e.Key = key.Value;
                e.Shift = Flag(e.Id, "shift", e.DefaultShift);
                e.Ctrl = Flag(e.Id, "ctrl", e.DefaultCtrl);
                e.Alt = Flag(e.Id, "alt", e.DefaultAlt);
                changed++;
            }
            catch (Exception ex)
            {
                A11yLog.Warning($"[键位表] 应用改键值失败 {e.Id}: {ex.Message}");
            }
        }
        KeyTable.RebuildIndex();
        KeyTable.VerifyAfterConfig();   // 贴完玩家的改键再自检一遍（玩家也可能造出"遮蔽"，只报日志）
        if (ignored > 0)
            A11yLog.Info($"[键位表] 忽略 {ignored} 条固定键位的历史改键值（J/K 这类不给改）");
        if (changed > 0)
            A11yLog.Info($"[键位表] 已应用 {changed} 条自定义键位（其余走出厂默认）");
    }

    /// <summary>读一个修饰键开关：字段缺 = 用出厂默认，字段在 = 按它（<c>true</c> 就是"要按着"）。</summary>
    static KeyTable.Req Flag(string id, string which, KeyTable.Req fallback)
    {
        if (!WkConfig.TryGetBool(Prefix + id + "." + which, out var b)) return fallback;
        return b ? KeyTable.Req.Yes : KeyTable.Req.No;
    }
}
