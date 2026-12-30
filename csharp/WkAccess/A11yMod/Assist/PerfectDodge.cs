using System.Reflection;
using WkAccess.A11y;

namespace WkAccess.A11yMod.Assist;

// Preserve the five gameplay patches of the supplied 2.4 DLL. Its sixth patch
// only writes IsInGame and polls a disabled hotkey. SceneMonitor owns that flag.
internal sealed class PerfectDodge : IDisposable
{
    internal const string Key = "battle.perfectDodge";
    private const string Owner = "WkAccess.PerfectDodgeV2.4";
    private static Type? _module;
    private static Action<float>? _damageLog;
    private bool _enabled;
    private Harmony? _hooks;

    private static Type LoadModule()
    {
        if (_module != null) return _module;
        using var input = typeof(PerfectDodge).Assembly.GetManifestResourceStream("WkAccess.PerfectDodgeV2.4.dll")
            ?? throw new InvalidDataException("Missing PerfectDodgeV2.4");
        using var bytes = new MemoryStream();
        input.CopyTo(bytes);
        var assembly = Assembly.Load(bytes.ToArray());
        return _module = assembly.GetType("PerfectDodgeV2.PerfectDodgeMod", true)!;
    }

    private static void Set(Type type, string name, object? value)
    {
        var field = type.GetField(name, BindingFlags.Public | BindingFlags.Static)
            ?? throw new MissingFieldException(type.FullName, name);
        field.SetValue(null, value);
    }

    private static void Configure(Type mod, bool active)
    {
        // Mirror the supplied 2.4 config. In automatic mode the original LoadConfig
        // sets AlwaysPerfectDodge = !AutoDodgeOnAttack && Config_AlwaysPerfectDodge.
        Set(mod, "IsInGame", false);
        Set(mod, "EnableHotkey", false);
        Set(mod, "HotkeyVirtualKey", 0);
        Set(mod, "ToggleAutoDodgeHotkey", string.Empty);
        Set(mod, "AutoDodgeOnAttack", active);
        Set(mod, "Config_AutoDodgeOnAttack", active);
        Set(mod, "Config_AlwaysPerfectDodge", true);
        Set(mod, "AlwaysPerfectDodge", false);
        Set(mod, "ExcludeForwardDodge", true);
        Set(mod, "Config_ExtendedWindowSeconds", 1f);
        Set(mod, "ExtendedWindowSeconds", active ? 1f : 0f);
        Set(mod, "IsHitPending", false);
        Set(mod, "HasCapturedVanilla", false);
        Set(mod, "VanillaTolerantTime", .18f);
        Set(mod, "LastHitTime", DateTime.MinValue);
        Set(mod, "LastHitPendingTime", DateTime.MinValue);
        Set(mod, "LastDodgeStartTime", DateTime.MinValue);
        Set(mod.Assembly.GetType("PerfectDodgeV2.Instances", true)!, "FInputActionProcessorInstance", null);
    }

    // 2.4 在调用 TryPreciseDodge 前写尝试标记。动画时间来自全局蒙太奇入口，
    // 可能属于其他角色。这些时间只能用来对照事件，不能证明闪避成功或实际扣血。
    private static Action<float> CreateDamageLog(Type mod)
    {
        FieldInfo Field(string name) => mod.GetField(name, BindingFlags.Public | BindingFlags.Static)
            ?? throw new MissingFieldException(mod.FullName, name);
        var ready = Field("IsInGame");
        var pending = Field("IsHitPending");
        var hit = Field("LastHitTime");
        var attempt = Field("LastHitPendingTime");
        var montage = Field("LastDodgeStartTime");

        return damage =>
        {
            var now = DateTime.UtcNow;
            string Age(FieldInfo field)
            {
                var stamp = (DateTime)field.GetValue(null)!;
                if (stamp == DateTime.MinValue) return "未记录";
                if (stamp > now) return "时钟异常";
                return (now - stamp).Ticks / TimeSpan.TicksPerMillisecond + "ms";
            }
            A11yLog.Info($"[PerfectDodge] 玩家结算伤害={damage:R}，原版就绪={ready.GetValue(null)}，" +
                $"待处理={pending.GetValue(null)}，距受击标记={Age(hit)}，距尝试标记={Age(attempt)}，" +
                $"距全局闪避类动画请求={Age(montage)}");
        };
    }

    internal static void NotePlayerDamage(float damage)
    {
        if (_damageLog == null || !(damage > 0) || float.IsInfinity(damage)) return;
        try
        {
            if (CombatAssists.Enabled(Key)) _damageLog(damage);
        }
        catch { _damageLog = null; } // 本次接入停止记录，不影响战斗、读屏或补丁。
    }

    // Mount once with the other mod hooks, outside the level FSM and damage callbacks.
    internal void Prepare()
    {
        if (_hooks != null) return;
        if (Harmony.HasAnyPatches("PerfectDodgeV2.4") || Harmony.HasAnyPatches(Owner))
            throw new InvalidOperationException("PerfectDodgeV2.4 is already active");
        var mod = LoadModule();
        Configure(mod, false);
        _hooks = new Harmony(Owner);
        try
        {
            Type Patch(string name) => mod.Assembly.GetType("PerfectDodgeV2.Patch_" + name, true)!;
            foreach (var name in new[] { "PreciseDodgeTolerantTime", "InPreciseDodgeWindow",
                "InputActionTrigger", "OnHandleNormalDamageEffect", "CastSkillWithAnimMontage" })
                _hooks.CreateClassProcessor(Patch(name)).Patch();
            if (_hooks.GetPatchedMethods().Count() != 5)
                throw new InvalidOperationException("PerfectDodgeV2.4 requires five gameplay patches");
            A11yLog.Info("[PerfectDodge] 2.4 已预备五个战斗补丁，未挂交互帧，等待角色就绪");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal void Refresh()
    {
        if (_hooks == null || _enabled) return;
        Configure(_module!, true);
        try { _damageLog = CreateDamageLog(_module!); }
        catch { _damageLog = null; }
        Set(_module!, "IsInGame", true);
        _enabled = true;
        A11yLog.Info("[PerfectDodge] 角色就绪，已启用原版自动闪避");
    }

    internal void Clear()
    {
        if (_hooks == null || !_enabled) return;
        _enabled = false;
        _damageLog = null;
        Configure(_module!, false);
    }

    public void Dispose()
    {
        var hooks = _hooks;
        if (hooks == null) return;
        Clear();
        hooks.UnpatchAll(Owner);
        _hooks = null;
        A11yLog.Info("[PerfectDodge] 已移除 2.4 补丁");
    }
}
