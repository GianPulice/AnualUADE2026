using System;
using UnityEngine;

/// <summary>
/// What changes in LEDGER.EXE's record (<see cref="LedgerModel"/>): a zone discovered, an item
/// retrieved or lost again. Subscribe in Awake, unsubscribe in OnDestroy.
/// </summary>
public static class LedgerEvents
{
    /// <summary>A zone was discovered for the first time this run (its id).</summary>
    public static event Action<string> OnZoneDiscovered;

    /// <summary>Anything in the record changed.</summary>
    public static event Action OnLedgerChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        OnZoneDiscovered = null;
        OnLedgerChanged = null;
    }

    public static void ZoneDiscovered(string zoneId) => OnZoneDiscovered?.Invoke(zoneId);
    public static void LedgerChanged() => OnLedgerChanged?.Invoke();
}
