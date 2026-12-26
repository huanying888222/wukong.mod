using System.Collections.Generic;

namespace WkAccess.A11yMod;

/// <summary>
/// AD659-06 玩家业务提醒的唯一措辞层。所有可改键的键名都在说话这一刻向 BindingKeyText 现取，
/// 因而帮助与提醒共用同一份有效绑定；清空时不拼入旧键，只保留可执行的动作说明。
/// 这里只生成字符串，不朗读、不执行操作，也不改变任何菜单的固定键。
/// </summary>
internal static class BindingPrompts
{
    const string ExportKeyId = "kb.menu.descriptionExport";

    internal static string LockWithoutScan(bool gamepad)
    {
        if (gamepad) return "请先短按选择目标";
        string? scan = BindingKeyText.Short("kb.scan.enemy", false);
        return scan == null ? "先扫描一个怪" : $"先按 {scan} 扫一个怪";
    }

    internal static string ScanAnyTarget()
    {
        var keys = new List<string>();
        foreach (string id in new[] { "kb.scan.building", "kb.scan.enemy", "kb.scan.interact" })
        {
            string? key = BindingKeyText.Short(id, false);
            if (!string.IsNullOrEmpty(key) && !keys.Contains(key!)) keys.Add(key!);
        }
        return keys.Count == 0 ? "先扫描一个目标" : $"先按 {string.Join("、", keys)} 扫一个目标";
    }

    internal static string MissingBuildingTarget()
    {
        string? scan = BindingKeyText.Short("kb.scan.building", false);
        return scan == null ? "先扫一个建筑" : $"先按 {scan} 扫一个建筑";
    }

    internal static string MissingInteractTarget()
    {
        string? scan = BindingKeyText.Short("kb.scan.interact", false);
        return scan == null ? "先扫一个可交互物" : $"先按 {scan} 扫一个可交互物";
    }

    internal static string SettingsWhileReviewOpen()
    {
        string? key = BindingKeyText.Short("kb.menu.settings", false);
        return key == null ? "复查记录开着，请先关闭复查再开设置菜单"
            : $"复查记录开着，先按 {key} 关掉复查再开设置菜单";
    }

    internal static string NoLockForTeleport()
    {
        string? key = BindingKeyText.Label("kb.world.lock", false);
        return key == null ? "没有锁定的目标，请先锁定一个目标" : $"没有锁定的目标，先按{key}锁定";
    }

    internal static string ExportEnablePrompt(string exportName)
    {
        string? key = BindingKeyText.Label(ExportKeyId, false);
        return key == null
            ? "开启，注意：日志可能透露剧情进度，只保存在本机。在设置菜单选择“" + exportName + "”，仅在本机打包成 ZIP 保存到桌面。"
            : "开启，注意：日志可能透露剧情进度，只保存在本机。按 " + key
              + "或在设置菜单选择“" + exportName + "”，仅在本机打包成 ZIP 保存到桌面。";
    }

    internal static string SoundPreviewEnterHint()
    {
        string? kb = BindingKeyText.Short("kb.sound.preview", false);
        string? pad = BindingKeyText.Short("kb.sound.preview", true);
        string preview = kb != null && pad != null ? $"按 {kb} 或手柄 {pad} 试听"
            : kb != null ? $"按 {kb} 试听"
            : pad != null ? $"按手柄 {pad} 试听"
            : "试听键未绑定";
        return "，" + preview + "，在音量项按回车或手柄 A 听用途说明。";
    }

    internal static string MarkerDescription()
    {
        string? kb = BindingKeyText.Short("kb.sonar.waypoint", false);
        string? pad = BindingKeyText.Short("kb.sonar.waypoint", true);
        string toggle = kb != null && pad != null ? $"可用{kb}或短按手柄{pad}临时启停。"
            : kb != null ? $"可用{kb}临时启停。"
            : pad != null ? $"可用短按手柄{pad}临时启停。"
            : "暂未绑定临时启停键。";
        return "把刚扫到的目标挂上路标声呐后，按目标方位和随距离变化的节拍持续提示，并按距离改变响度。战斗中主界面" + toggle
            + "关闭总开关会停止这一路并清除临时开关和锚点，不改变扫描提示音或其他声道。";
    }
}
