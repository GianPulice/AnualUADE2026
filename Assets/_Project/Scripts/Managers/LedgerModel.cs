using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// LEDGER.EXE's record of the run: which zones the player has reached and which items they have
/// retrieved, with the Architect's clock time of the first pickup. It counts what was found, not what
/// is carried: an item used or discarded stays RETRIEVED. Only a capture that takes a puzzle's reward
/// back (<see cref="PuzzleCaptureRestart.RewardLost"/>) puts it back to AWAITING.
///
/// It also remembers what changed since the ledger was last opened (a zone discovered, an item
/// retrieved or lost), so the window animates exactly that once (<see cref="MarkOpened"/>).
///
/// Static, like <see cref="ConsoleLog"/>: nothing to place in a scene. A new session empties it; the
/// save keeps it (<see cref="Snapshot"/> / <see cref="Restore"/>).
/// </summary>
public static class LedgerModel
{
    private struct Retrieved
    {
        public SO_InventoryItem Item;
        public float ClockSeconds;
    }

    private static readonly List<string> discovered = new List<string>();
    private static readonly Dictionary<string, Retrieved> retrieved = new Dictionary<string, Retrieved>();
    private static readonly HashSet<string> changedZones = new HashSet<string>();
    private static readonly HashSet<string> changedItems = new HashSet<string>();
    private static readonly HashSet<string> warnedOrphans = new HashSet<string>();
    private static readonly HashSet<string> retrievedBeforeLoad = new HashSet<string>();

    public static IReadOnlyList<string> DiscoveredZoneIds => discovered;
    public static bool HasChanges => changedZones.Count > 0 || changedItems.Count > 0;
    public static bool ZoneChanged(string zoneId) => zoneId != null && changedZones.Contains(zoneId);
    public static bool ItemChanged(string itemId) => itemId != null && changedItems.Contains(itemId);
    public static bool IsDiscovered(string zoneId) => discovered.Contains(zoneId);
    public static bool IsRetrieved(string itemId) => itemId != null && retrieved.ContainsKey(itemId);

    /// <summary>Retrieved before the save this run was loaded from: its pickup must not be in the level again.</summary>
    public static bool WasRetrievedBeforeLoad(string itemId) => itemId != null && retrievedBeforeLoad.Contains(itemId);

    /// <summary>Clock time (seconds of the day) of the first pickup, or null while AWAITING.</summary>
    public static float? RetrievedAt(string itemId) =>
        itemId != null && retrieved.TryGetValue(itemId, out Retrieved r) ? r.ClockSeconds : (float?)null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Clear();

    // After SubsystemRegistration, where the events it listens to are cleared.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
    private static void Hook()
    {
        InventoryEvents.OnItemAdded -= HandleItemAdded;
        InventoryEvents.OnItemAdded += HandleItemAdded;
        PuzzleCaptureRestart.RewardLost -= HandleRewardLost;
        PuzzleCaptureRestart.RewardLost += HandleRewardLost;
        GameSession.OnNewSessionStarting -= Clear;
        GameSession.OnNewSessionStarting += Clear;
    }

    private static void Clear()
    {
        discovered.Clear();
        retrieved.Clear();
        changedZones.Clear();
        changedItems.Clear();
        warnedOrphans.Clear();
        retrievedBeforeLoad.Clear();
    }

    /// <summary>The player has reached <paramref name="zone"/>: the Architect's clock moves on to the
    /// zone's arrival time if it is behind (<see cref="SO_ZoneDefinition.ArrivalClockSeconds"/>). A
    /// second time does nothing, and neither does a save's record (<see cref="Restore"/>).</summary>
    public static void Discover(SO_ZoneDefinition zone)
    {
        if (zone == null || string.IsNullOrEmpty(zone.ZoneId) || discovered.Contains(zone.ZoneId)) return;

        float arrival = zone.ArrivalClockSeconds;
        if (arrival >= 0f) TaskbarClock.AdvanceTo(arrival);

        discovered.Add(zone.ZoneId);
        changedZones.Add(zone.ZoneId);
        Debug.Log($"[{nameof(LedgerModel)}] Zone discovered: {zone.ZoneId} — {zone.DisplayName}.");
        LedgerEvents.ZoneDiscovered(zone.ZoneId);
        LedgerEvents.LedgerChanged();
    }

    /// <summary>The ledger was just opened and showed the changes: forget them.</summary>
    public static void MarkOpened()
    {
        changedZones.Clear();
        changedItems.Clear();
    }

    private static void HandleItemAdded(SO_InventoryItem item)
    {
        if (item == null || string.IsNullOrEmpty(item.ItemID) || retrieved.ContainsKey(item.ItemID)) return;

        retrieved[item.ItemID] = new Retrieved { Item = item, ClockSeconds = TaskbarClock.NowSeconds };
        changedItems.Add(item.ItemID);
        LedgerEvents.LedgerChanged();
    }

    private static void HandleRewardLost(SO_InventoryItem item)
    {
        if (item == null || !retrieved.Remove(item.ItemID)) return;

        // Its puzzle restarts and may drop it on the floor again: that pickup must stay.
        retrievedBeforeLoad.Remove(item.ItemID);

        changedItems.Add(item.ItemID);
        LedgerEvents.LedgerChanged();
    }

    // -- For the window ---------------------------------------------------------------------------

    /// <summary>Ledger group of an item category: KEYS, COMPONENTS, ESSENTIAL, NOTES.</summary>
    public static int GroupOf(ItemCategory category)
    {
        switch (category)
        {
            case ItemCategory.Key: return 0;
            case ItemCategory.Component: return 1;
            case ItemCategory.Special: return 2;
            default: return 3;
        }
    }

    /// <summary>
    /// The discovered zones in catalog order, each with all its placed items and their state. An item
    /// retrieved that no zone lists (a test item, one not added to its zone yet) goes into the last
    /// discovered zone, with a warning once. The first zone always counts as discovered.
    /// </summary>
    public static List<LedgerZone> BuildZones(SO_ZoneCatalog catalog)
    {
        var result = new List<LedgerZone>();
        if (catalog == null) return result;

        SO_ZoneDefinition first = catalog.First;
        var shown = new List<SO_ZoneDefinition>();
        foreach (SO_ZoneDefinition zone in catalog.Zones)
            if (zone != null && (zone == first || discovered.Contains(zone.ZoneId))) shown.Add(zone);
        shown.Sort((a, b) => a.Order.CompareTo(b.Order));

        var listed = new HashSet<string>();
        foreach (SO_InventoryItem item in catalog.AllItems()) listed.Add(item.ItemID);

        for (int i = 0; i < shown.Count; i++)
        {
            var items = new List<LedgerItem>();
            foreach (SO_InventoryItem item in shown[i].PlacedItems)
                if (item != null) items.Add(ToLedgerItem(item));

            if (i == shown.Count - 1)
            {
                foreach (KeyValuePair<string, Retrieved> pair in retrieved)
                {
                    if (listed.Contains(pair.Key) || pair.Value.Item == null) continue;
                    if (warnedOrphans.Add(pair.Key))
                        Debug.LogWarning($"[{nameof(LedgerModel)}] '{pair.Key}' is in no zone of the catalog: " +
                                         $"listed under {shown[i].ZoneId}. Add it to its SO_ZoneDefinition.");
                    items.Add(ToLedgerItem(pair.Value.Item));
                }
            }

            result.Add(new LedgerZone(shown[i].ZoneId, shown[i].DisplayName, items));
        }

        return result;
    }

    private static LedgerItem ToLedgerItem(SO_InventoryItem item) =>
        new LedgerItem(item.ItemID, item.ItemName, GroupOf(item.Category), IsRetrieved(item.ItemID), RetrievedAt(item.ItemID));

    // -- Save -------------------------------------------------------------------------------------

    public static void Snapshot(List<string> zoneIds, List<SavedRetrieved> items)
    {
        zoneIds.Clear();
        zoneIds.AddRange(discovered);
        items.Clear();
        foreach (KeyValuePair<string, Retrieved> pair in retrieved)
            items.Add(new SavedRetrieved { itemId = pair.Key, clockSeconds = pair.Value.ClockSeconds });
    }

    /// <summary>Puts a saved record back. Nothing is marked as changed: the player saw it before.</summary>
    public static void Restore(List<string> zoneIds, List<SavedRetrieved> items, SO_ZoneCatalog catalog)
    {
        Clear();
        if (zoneIds != null)
            foreach (string id in zoneIds)
                if (!string.IsNullOrEmpty(id) && !discovered.Contains(id)) discovered.Add(id);

        if (items == null) return;
        List<SO_InventoryItem> all = catalog != null ? catalog.AllItems() : new List<SO_InventoryItem>();
        foreach (SavedRetrieved saved in items)
        {
            if (saved == null || string.IsNullOrEmpty(saved.itemId)) continue;
            retrievedBeforeLoad.Add(saved.itemId);
            retrieved[saved.itemId] = new Retrieved
            {
                Item = all.Find(i => i.ItemID == saved.itemId),
                ClockSeconds = saved.clockSeconds,
            };
        }
    }
}
