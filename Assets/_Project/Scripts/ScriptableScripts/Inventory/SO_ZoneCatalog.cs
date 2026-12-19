using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Every zone of the game, for whoever has to turn a saved zone id or item id back into assets: the
/// ledger window and the save system. Add a zone here when it is created.
/// </summary>
[CreateAssetMenu(menuName = "WIRED/Inventory/Zone Catalog", fileName = "SO_ZoneCatalog")]
public class SO_ZoneCatalog : ScriptableObject
{
    [SerializeField] private List<SO_ZoneDefinition> zones = new List<SO_ZoneDefinition>();

    public IReadOnlyList<SO_ZoneDefinition> Zones => zones;

    /// <summary>The first zone (lowest order): where a run starts.</summary>
    public SO_ZoneDefinition First
    {
        get
        {
            SO_ZoneDefinition first = null;
            foreach (SO_ZoneDefinition zone in zones)
                if (zone != null && (first == null || zone.Order < first.Order)) first = zone;
            return first;
        }
    }

    public SO_ZoneDefinition FindZone(string zoneId)
    {
        foreach (SO_ZoneDefinition zone in zones)
            if (zone != null && zone.ZoneId == zoneId) return zone;
        return null;
    }

    /// <summary>Every item placed in any zone, once.</summary>
    public List<SO_InventoryItem> AllItems()
    {
        var all = new List<SO_InventoryItem>();
        foreach (SO_ZoneDefinition zone in zones)
        {
            if (zone == null) continue;
            foreach (SO_InventoryItem item in zone.PlacedItems)
                if (item != null && !all.Contains(item)) all.Add(item);
        }
        return all;
    }

    /// <summary>The zone <paramref name="item"/> was placed in, or null.</summary>
    public SO_ZoneDefinition ZoneOf(SO_InventoryItem item)
    {
        foreach (SO_ZoneDefinition zone in zones)
            if (zone != null && zone.Contains(item)) return zone;
        return null;
    }
}
