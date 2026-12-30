using WkAccess.A11y;
using WkAccess.BM;
using WkAccess.BM.Battle;

namespace WkAccess.A11yMod;

public static class BattleSpeaker
{
    public static bool Enabled { get; private set; }
    public static bool ReceivedEnabled { get; private set; }
    static readonly DamageWindow Outgoing = new(), Incoming = new();

    internal static bool Pending => Outgoing.Pending || Incoming.Pending;
    public static void Stop() { Outgoing.Clear(); Incoming.Clear(); }
    public static void SetEnabled(bool on) { Enabled = on; if (!on) Outgoing.Clear(); }
    public static void SetReceivedEnabled(bool on) { ReceivedEnabled = on; if (!on) Incoming.Clear(); }

    public static void OnMonsterDamage(float damage, AActor? victim)
    {
        if (Enabled && CanReport()) Outgoing.Add(damage, victim);
    }

    public static void OnPlayerDamage(float damage, AActor? attacker)
    {
        if (ReceivedEnabled && CanReport()) Incoming.Add(damage, attacker);
    }

    static bool CanReport() => GameState.IsInGame && !EnvironmentScanSpeaker.IsInputPageBlocked();

    // Evt_OnUnitBeHurt and the shared frame hook both run on the game thread.
    // Merge hits to one source/target only; never queue an old world on a worker timer.
    sealed class DamageWindow
    {
        readonly Dictionary<IntPtr, decimal> _pending = new();
        int _start;
        public bool Pending => _pending.Count > 0;

        public void Add(float damage, AActor? other)
        {
            if (!(damage > 0 && damage < (float)decimal.MaxValue)) return;
            if (_pending.Count == 0) _start = Environment.TickCount;
            IntPtr id = other is { IsDestroyed: false } ? other.Address : IntPtr.Zero;
            _pending.TryGetValue(id, out decimal amount);
            decimal value = (decimal)damage;
            if (value > 0 && decimal.MaxValue - amount >= value) _pending[id] = amount + value;
        }

        public void Clear() => _pending.Clear();

        public void Flush(List<string> lines)
        {
            if (_pending.Count == 0 || unchecked(Environment.TickCount - _start) < 150) return;
            foreach (var value in _pending.Values) lines.Add(value.ToString("0.############################", System.Globalization.CultureInfo.InvariantCulture));
            Clear();
        }
    }

    static readonly List<string> DamageLines = new();
    internal static void Deliver()
    {
        DamageLines.Clear();
        Outgoing.Flush(DamageLines);
        Incoming.Flush(DamageLines);
        if (DamageLines.Count > 0 && CanReport())
            A11yTolk.Speak(string.Join(CombatText.Labels["speech.fieldSeparator"], DamageLines), interrupt: true);
    }

    public static void OnStatusKeyShortPress(bool isInteractKey) => Query(PlayerStatusGroup.Main, isInteractKey);
    public static void OnStaminaEnergyKeyShortPress(bool isInteractKey) => Query(PlayerStatusGroup.Stamina, isInteractKey);
    public static void OnVigorFabaoKeyShortPress(bool isInteractKey) => Query(PlayerStatusGroup.Equipment, isInteractKey);

    static void Query(PlayerStatusGroup group, bool isInteractKey)
    {
        try
        {
            if (isInteractKey && BattleStatusReader.HasInteractableNearby()) return;
            string text = BattleStatusReader.Read(group);
            if (text.Length != 0) A11yTolk.Speak(text, interrupt: true);
        }
        catch (Exception error) { CombatText.Fault("player.query", error); }
    }
}
