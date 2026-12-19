using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One zone of the facility, as LEDGER.EXE lists it: its id ("ZONE_01"), its name ("THE FACTORY"),
/// its place in the list and everything the Architect put in it — the pickups on the floor and the
/// puzzle rewards alike. What is not picked up yet shows as AWAITING: he already knows what is there.
/// Discovered when the player first enters it (<see cref="ZoneEntryTrigger"/>, or the end-of-zone
/// teleport, <see cref="Zone2EntryTeleport"/>).
/// </summary>
[CreateAssetMenu(menuName = "WIRED/Inventory/Zone Definition", fileName = "SO_Zone_")]
public class SO_ZoneDefinition : ScriptableObject
{
    [Tooltip("Shown as the block's id, e.g. ZONE_01. Also what the save keeps.")]
    [SerializeField] private string zoneId = "ZONE_01";

    [Tooltip("Shown after the id, e.g. THE FACTORY.")]
    [SerializeField] private string displayName = "THE FACTORY";

    [Tooltip("Order in the ledger, lowest first.")]
    [SerializeField] private int order;

    [Tooltip("The Architect's clock when the player first reaches this zone, HH:MM (02:00 for zone 2). " +
             "The taskbar clock jumps forward to it if it is behind, never back. Empty = no change.")]
    [SerializeField] private string arrivalClock = "";

    [Tooltip("Every item placed in this zone: pickups and puzzle rewards.")]
    [SerializeField] private List<SO_InventoryItem> placedItems = new List<SO_InventoryItem>();

    public string ZoneId => zoneId;
    public string DisplayName => displayName;
    public int Order => order;

    /// <summary>Seconds of the day of <see cref="arrivalClock"/>; -1 when it is empty: arriving here
    /// leaves the clock alone.</summary>
    public float ArrivalClockSeconds =>
        string.IsNullOrWhiteSpace(arrivalClock) ? -1f : TaskbarText.ParseClock(arrivalClock);
    public IReadOnlyList<SO_InventoryItem> PlacedItems => placedItems;

    public bool Contains(SO_InventoryItem item) => item != null && placedItems.Contains(item);
}
