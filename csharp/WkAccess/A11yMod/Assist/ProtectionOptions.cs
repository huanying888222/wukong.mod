namespace WkAccess.A11yMod.Assist;

// Only the game adapter can classify a confirmed attack or stage of a synchronized action.
internal enum PlayerEffect
{
    Unknown, Stagger, Knockdown, Launch, Knockback, EnemyImmobilize,
    EnemyGrabPreCheck, SyncAlreadyStarted, ForcedSync, Interaction,
    Freeze, Burn, Poison, Thunder, Wind, Mud, SpiderSilk
}

// Reflect only the successfully attached hooks. A failed option has no effect.
internal sealed class ProtectionOptions
{
    private bool _stagger, _banes, _terrain;

    public void Set(string key, bool enabled)
    {
        switch (key)
        {
            case EffectProtectionRules.Stagger: _stagger = enabled; break;
            case EffectProtectionRules.Banes: _banes = enabled; break;
            case EffectProtectionRules.Terrain: _terrain = enabled; break;
            default: throw new ArgumentOutOfRangeException(nameof(key));
        }
    }

    public bool Prevent(PlayerEffect effect, bool currentPlayer, bool scripted)
    {
        if (!currentPlayer || scripted) return false;
        return effect switch
        {
            PlayerEffect.Stagger or PlayerEffect.Knockdown or PlayerEffect.Launch or
            PlayerEffect.Knockback or PlayerEffect.EnemyImmobilize or PlayerEffect.EnemyGrabPreCheck
                => _stagger,
            PlayerEffect.Freeze or PlayerEffect.Burn or PlayerEffect.Poison or PlayerEffect.Thunder
                => _banes,
            PlayerEffect.Wind or PlayerEffect.Mud or PlayerEffect.SpiderSilk
                => _terrain,
            _ => false
        };
    }
}
