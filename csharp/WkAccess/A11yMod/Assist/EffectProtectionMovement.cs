using System.Reflection;
using System.Reflection.Emit;
using static WkAccess.A11yMod.Assist.EffectProtectionRules;

namespace WkAccess.A11yMod.Assist;

internal sealed partial class EffectProtection
{
    // The game's buffs can change any immunity while the option is on. Extend only three
    // local boolean expressions in this method. Never save or overwrite a native immunity.
    private static IEnumerable<CodeInstruction> MovementChecks(IEnumerable<CodeInstruction> instructions)
    {
        var check = AccessTools.DeclaredMethod(typeof(EffectProtection), nameof(Immune));
        var seen = new HashSet<PlayerEffect>();
        foreach (var code in instructions)
        {
            yield return code;
            if ((code.opcode != OpCodes.Call && code.opcode != OpCodes.Callvirt) ||
                code.operand is not MethodInfo getter || getter.DeclaringType?.FullName != "b1.BUC_HardMoveData" ||
                getter.ReturnType != typeof(bool) || getter.IsStatic || getter.GetParameters().Length != 0) continue;
            var effect = Movement(getter.Name);
            if (effect == PlayerEffect.Unknown) continue;
            if (!seen.Add(effect)) throw new InvalidOperationException("Duplicate hard movement check");
            yield return new CodeInstruction(OpCodes.Ldarg_0);
            yield return new CodeInstruction(OpCodes.Ldc_I4, (int)effect);
            yield return new CodeInstruction(OpCodes.Call, check);
        }
        if (seen.Count != 3) throw new MissingMethodException("Unexpected hard movement checks");
    }

    private static bool Immune(bool native, UActorCompBaseCS component, PlayerEffect effect)
    {
        var self = _current;
        if (native || self?._player == null || !FThreading.IsInGameThread()) return native;
        try { return Prevent(self._selected, effect, self.Live(self._terrain, component.GetOwner()), false); }
        catch (Exception error) { self.Fault(self._terrain, error); return native; }
    }
}
