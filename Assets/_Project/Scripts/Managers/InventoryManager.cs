using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class InventoryManager : Singleton<InventoryManager>, ISessionResettable
{
    [Header("Initial data (optional, for testing)")]
    [SerializeField] private List<SO_InventoryItem> initialItems = new List<SO_InventoryItem>();

    [Header("Rules")]
    [Tooltip("One-Special-at-a-time rule for the hub cores. Empty = no limit.")]
    [SerializeField] private SO_SpecialItemRules specialItemRules;

    [Header("Ledger")]
    [Tooltip("Every zone and what was placed in it: LEDGER.EXE lists it, and a loaded save turns its " +
             "item and zone IDs back into assets with it.")]
    [SerializeField] private SO_ZoneCatalog zoneCatalog;

    // The internal list. Private — the outside world only reads through GetAllItems().
    private List<SO_InventoryItem> items = new List<SO_InventoryItem>();

    // What the player has not looked at yet: picked up, never selected in the inventory (NEW), and
    // notes never read. Session state only — like the list itself, it is not saved.
    private readonly HashSet<SO_InventoryItem> unseen = new HashSet<SO_InventoryItem>();
    private readonly HashSet<SO_InventoryItem> read = new HashSet<SO_InventoryItem>();

    // -- Unity --------------------
    void Awake()
    {
        CreateSingleton(true);
        SeedInitialItems();
        GameSession.Register(this);
    }

    void OnDestroy()
    {
        GameSession.Unregister(this);
    }

    private void SeedInitialItems()
    {
        // Testing only
        foreach (SO_InventoryItem item in initialItems)
        {
            if (item != null) items.Add(item);
        }
    }

    // -- Read only ----------
    public IReadOnlyList<SO_InventoryItem> GetAllItems() => items.AsReadOnly();

    public IEnumerable<SO_InventoryItem> GetItemsByCategory(ItemCategory category) =>
       items.Where(i => i.Category == category);

    public bool HasItem(SO_InventoryItem item) =>
        item != null && items.Contains(item);
    public bool HasMetallicItem() =>
       items.Any(i => i.IsMetallic);
    public List<string> GetItemIDs() =>
        items.Select(i => i.ItemID).ToList();

    /// <summary>Picked up and not yet selected in the inventory.</summary>
    public bool IsNew(SO_InventoryItem item) => item != null && unseen.Contains(item);

    /// <summary>A note the player has already read.</summary>
    public bool IsRead(SO_InventoryItem item) => item != null && read.Contains(item);

    public SO_SpecialItemRules SpecialItemRules => specialItemRules;

    public SO_ZoneCatalog ZoneCatalog => zoneCatalog;

    /// <summary>The Special item currently carried, or null.</summary>
    public SO_InventoryItem CarriedSpecial =>
        items.FirstOrDefault(i => i.Category == ItemCategory.Special);

    /// <summary>
    /// False only when <see cref="SO_SpecialItemRules.LimitOneSpecialAtATime"/> is on, the item is
    /// a Special and another Special is already carried. Checked by the pickups and by
    /// <see cref="PuzzleRewardDelivery"/>; <see cref="AddItem"/> itself does not enforce it.
    /// </summary>
    public bool CanCarry(SO_InventoryItem item)
    {
        if (item == null) return false;
        if (specialItemRules == null || !specialItemRules.LimitOneSpecialAtATime) return true;
        if (item.Category != ItemCategory.Special) return true;
        return CarriedSpecial == null;
    }

    // -- Mutation (only through these methods) ----------
    public void AddItem(SO_InventoryItem item)
    {
        if (item == null)
        {
            Debug.LogWarning("[InventoryManager] AddItem: item is null.");
            return;
        }

        items.Add(item);
        unseen.Add(item);
        Debug.Log($"[Inventory] + {item.ItemName}");
        InventoryEvents.ItemAdded(item);
    }

    /// <summary>The player has seen the item in the inventory: it loses its NEW mark.</summary>
    public void MarkSeen(SO_InventoryItem item)
    {
        if (item != null) unseen.Remove(item);
    }

    /// <summary>The player has read the note: its row goes grey.</summary>
    public void MarkRead(SO_InventoryItem item)
    {
        if (item != null && item.Category == ItemCategory.Note) read.Add(item);
    }

    /// <summary>
    /// Adds an item that was NOT picked up from the world (a puzzle reward, a scripted grant, etc.).
    /// Fires <see cref="InventoryEvents.OnItemAdded"/> as usual so existing inventory UI updates,
    /// and additionally fires <see cref="InventoryEvents.OnItemAutoAdded"/> so a dedicated notice
    /// UI can show a "'name' added to inventory" line only for automatic grants.
    /// </summary>
    public void AddItemAuto(SO_InventoryItem item)
    {
        if (item == null)
        {
            Debug.LogWarning("[InventoryManager] AddItemAuto: item is null.");
            return;
        }

        AddItem(item);
        InventoryEvents.ItemAutoAdded(item);
    }

    public void DiscardItem(SO_InventoryItem item)
    {
        if (!ValidateItemExists(item, "DiscardItem")) return;

        items.Remove(item);
        unseen.Remove(item);
        Debug.Log($"[Inventory] Discarded: {item.ItemName}");
        InventoryEvents.ItemRemoved(item);
    }

    public void ConsumeItem(SO_InventoryItem item)
    {
        if (!ValidateItemExists(item, "ConsumeItem")) return;

        if (!item.IsConsumable)
        {
            Debug.LogWarning($"[InventoryManager] ConsumeItem: {item.ItemName} is not consumable.");
            return;
        }

        items.Remove(item);
        unseen.Remove(item);
        Debug.Log($"[Inventory] Consumed: {item.ItemName}");
        InventoryEvents.ItemConsumed(item);
        InventoryEvents.ItemRemoved(item);
    }

    /// <summary>
    /// Empties the inventory, raising <see cref="InventoryEvents.OnItemRemoved"/> per item so any
    /// open UI follows. Nothing calls it on a level change any more (19/12): the inventory travels
    /// with the player and LEDGER.EXE folds the earlier zones. Unlike
    /// <see cref="ResetForNewSession"/> it does not re-seed the testing list.
    /// </summary>
    public void ClearAll()
    {
        if (items.Count == 0) return;

        List<SO_InventoryItem> removed = new List<SO_InventoryItem>(items);
        items.Clear();
        unseen.Clear();
        read.Clear();

        foreach (SO_InventoryItem item in removed)
            InventoryEvents.ItemRemoved(item);

        Debug.Log($"[Inventory] Cleared ({removed.Count} item(s)).");
    }

    /// <summary>
    /// <see cref="ISessionResettable"/> — dispatched by <see cref="GameSession.BeginNewSession"/>.
    /// Drops every picked-up item and re-seeds the testing list so the next run starts fresh.
    /// Runs while the gameplay scene is unloaded, so no UI events are raised.
    /// </summary>
    public void ResetForNewSession()
    {
        items.Clear();
        unseen.Clear();
        read.Clear();
        SeedInitialItems();
    }

    /// <summary>
    /// Restores the list from a save. Called by the save system.
    /// items: every SO_InventoryItem in the project, used to look them up by ID.
    /// </summary>
    public void RestoreFromIDs(List<string> savedIDs, List<SO_InventoryItem> allPossibleItems)
    {
        items.Clear();
        unseen.Clear();

        foreach (string id in savedIDs)
        {
            SO_InventoryItem found = allPossibleItems.Find(i => i.ItemID == id);
            if (found != null) items.Add(found);
            else Debug.LogWarning($"[InventoryManager] RestoreFromIDs: no item found with ID '{id}'.");
        }
    }
    // -- IsValidCheck --------------
    private bool ValidateItemExists(SO_InventoryItem item, string callerName)
    {
        if (item == null)
        {
            Debug.LogWarning($"[InventoryManager] {callerName}: item is null.");
            return false;
        }

        if (!items.Contains(item))
        {
            Debug.LogWarning($"[InventoryManager] {callerName}: '{item.ItemName}' is not in the inventory.");
            return false;
        }

        return true;
    }
}
