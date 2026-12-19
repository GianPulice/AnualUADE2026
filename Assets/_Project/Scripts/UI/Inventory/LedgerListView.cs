using Cysharp.Threading.Tasks;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The list of LEDGER.EXE: every discovered zone with everything the Architect placed in it
/// (<see cref="LedgerModel.BuildZones"/>, laid out by <see cref="LedgerLayout"/>).
///
///   zone divider     "[-] ZONE_02 - THE BASEMENT ..... 03/07"   (<see cref="ZoneDividerView"/>)
///   group label      "// KEYS"                                    (<see cref="GroupLabelView"/>)
///   carried item     selectable, opens its detail                 (<see cref="ItemSlotView"/>)
///   any other item   AWAITING, or RETRIEVED and used up           (<see cref="LedgerRowView"/>)
///
/// From the second zone on, each divider folds its zone, and a new zone folds the earlier ones (so
/// the list does not grow level after level). When the ledger opens and something changed since
/// the last time (<see cref="LedgerModel.HasChanges"/>), the changed lines sweep once
/// (<see cref="PlayUpdateSweep"/>); a folded zone with a changed item sweeps its divider. Pooled, rebuilt on every refresh. Knows nothing about selection
/// rules: clicks go to <see cref="InventoryManagerUI"/>.
/// </summary>
public class LedgerListView : MonoBehaviour
{
    [Header("List container")]
    [SerializeField] private Transform itemListContainer;   // ScrollRect Content
    [SerializeField] private ScrollRect scrollRect;
    [SerializeField] private RectTransform viewport;

    [Header("List header")]
    [Tooltip("Optional. The column header above the list.")]
    [SerializeField] private TextMeshProUGUI listHeaderText;
    [Tooltip("Character width of the header row. Match it to the rows' rowCharWidth.")]
    [SerializeField] private int headerCharWidth = 40;

    [Header("Prefabs")]
    [SerializeField] private ItemSlotView itemSlotPrefab;
    [SerializeField] private GroupLabelView groupLabelPrefab;
    [SerializeField] private LedgerRowView ledgerRowPrefab;
    [SerializeField] private ZoneDividerView zoneDividerPrefab;

    [Header("Footer (optional)")]
    [SerializeField] private TextMeshProUGUI footerText;
    [Tooltip("The Architect's last console lines, under the list.")]
    [SerializeField] private TextMeshProUGUI consoleText;
    [SerializeField, Min(1)] private int consoleLines = 2;

    [Header("State updated")]
    [SerializeField, Min(0f)] private float sweepStartDelay = 0.25f;
    [SerializeField, Min(0f)] private float sweepStagger = 0.04f;

    [Header("Root panel")]
    [SerializeField] private GameObject rootPanel;

    private readonly Queue<ItemSlotView> slotPool = new Queue<ItemSlotView>();
    private readonly Queue<GroupLabelView> groupLabelPool = new Queue<GroupLabelView>();
    private readonly Queue<LedgerRowView> rowPool = new Queue<LedgerRowView>();
    private readonly Queue<ZoneDividerView> dividerPool = new Queue<ZoneDividerView>();

    private readonly List<ItemSlotView> activeSlots = new List<ItemSlotView>();
    private readonly List<GroupLabelView> activeGroupLabels = new List<GroupLabelView>();
    private readonly List<LedgerRowView> activeRows = new List<LedgerRowView>();
    private readonly List<ZoneDividerView> activeDividers = new List<ZoneDividerView>();

    // Every line in list order, with its zone and item, for the sweep.
    private readonly List<(Component line, string zoneId, string itemId)> lines = new List<(Component, string, string)>();
    private readonly HashSet<string> folded = new HashSet<string>();
    // Zones this view has already listed: a new one folds the earlier ones. LevelUI comes back with
    // every level, so a level starts with only its latest zone open.
    private readonly HashSet<string> knownZones = new HashSet<string>();
    // Folded zones with an item that changed: their divider sweeps instead.
    private readonly HashSet<string> foldedWithChanges = new HashSet<string>();
    private InventoryManager lastModel;

    // ── Public API ───────────────────────────────────────────────────────────

    public void SetVisible(bool visible)
    {
        if (rootPanel != null) rootPanel.SetActive(visible);
    }

    /// <summary>Rebuilds the whole list from the inventory and the ledger record.</summary>
    public void RefreshList(InventoryManager model)
    {
        lastModel = model;
        ReturnAllToPool();

        SO_ZoneCatalog catalog = model.ZoneCatalog;
        List<LedgerZone> zones = catalog != null ? LedgerModel.BuildZones(catalog) : CarriedOnly(model);
        List<LedgerRow> rows = LedgerLayout.Build(zones);

        var carried = new Dictionary<string, SO_InventoryItem>();
        foreach (SO_InventoryItem item in model.GetAllItems())
            if (item != null && !carried.ContainsKey(item.ItemID)) carried[item.ItemID] = item;

        var icons = new Dictionary<string, Sprite>();
        if (catalog != null)
            foreach (SO_InventoryItem item in catalog.AllItems()) icons[item.ItemID] = item.ItemIcon;

        bool foldable = zones.Count > 1;

        // A new zone: the earlier ones fold, so the ledger does not grow with every zone.
        bool newZone = false;
        foreach (LedgerZone zone in zones) newZone |= knownZones.Add(zone.Id);
        if (newZone && foldable)
            for (int i = 0; i < zones.Count - 1; i++) folded.Add(zones[i].Id);

        foldedWithChanges.Clear();
        foreach (LedgerZone zone in zones)
        {
            if (!folded.Contains(zone.Id)) continue;
            foreach (LedgerItem item in zone.Items)
                if (LedgerModel.ItemChanged(item.Id)) { foldedWithChanges.Add(zone.Id); break; }
        }

        int objects = 0, retrieved = 0;
        string currentZone = null;

        foreach (LedgerRow row in rows)
        {
            switch (row.Kind)
            {
                case LedgerRowKind.ZoneHeader:
                    currentZone = row.ZoneId;
                    objects += row.Total;
                    retrieved += row.RetrievedCount;
                    ZoneDividerView divider = Take(dividerPool, zoneDividerPrefab, activeDividers);
                    if (divider != null)
                    {
                        divider.Setup(row, foldable, foldable && folded.Contains(row.ZoneId), ToggleFold);
                        lines.Add((divider, row.ZoneId, null));
                    }
                    break;

                case LedgerRowKind.CategoryHeader:
                    if (IsFolded(currentZone, foldable)) break;
                    GroupLabelView label = Take(groupLabelPool, groupLabelPrefab, activeGroupLabels);
                    label.Setup(CategoryOf(row.Category));
                    lines.Add((label, row.ZoneId, null));
                    break;

                case LedgerRowKind.Item:
                    if (IsFolded(currentZone, foldable)) break;
                    if (carried.TryGetValue(row.ItemId, out SO_InventoryItem item))
                    {
                        ItemSlotView slot = Take(slotPool, itemSlotPrefab, activeSlots);
                        slot.Setup(item, row.Number, OnSlotClicked, model.IsNew(item), model.IsRead(item), row.Seconds);
                        lines.Add((slot, row.ZoneId, row.ItemId));
                    }
                    else if (ledgerRowPrefab != null)
                    {
                        LedgerRowView line = Take(rowPool, ledgerRowPrefab, activeRows);
                        icons.TryGetValue(row.ItemId, out Sprite icon);
                        line.Setup(row, icon);
                        lines.Add((line, row.ZoneId, row.ItemId));
                    }
                    break;
            }
        }

        for (int i = 0; i < lines.Count; i++) lines[i].line.transform.SetSiblingIndex(i);

        if (listHeaderText != null)
            listHeaderText.text = InventoryTextFormat.DotLeader("#  OBJECT", "STATUS    TIME", headerCharWidth);
        if (footerText != null)
            footerText.text = $"{objects:00} OBJECTS | {retrieved:00} RETRIEVED | SYNCED";
        RefreshConsole();

        CheckScrollNeeded().Forget();
    }

    /// <summary>
    /// The ledger just opened: every line that changed since the last time sweeps once (a new zone
    /// sweeps its whole block), then the changes are forgotten.
    /// </summary>
    public void PlayUpdateSweep()
    {
        if (!LedgerModel.HasChanges) return;

        int index = 0;
        foreach ((Component line, string zoneId, string itemId) in lines)
        {
            bool changed = LedgerModel.ZoneChanged(zoneId) || LedgerModel.ItemChanged(itemId) ||
                           (itemId == null && line is ZoneDividerView && foldedWithChanges.Contains(zoneId));
            if (!changed || !line.TryGetComponent(out LedgerRowSweep sweep)) continue;
            sweep.Play(sweepStartDelay + sweepStagger * index++);
        }

        LedgerModel.MarkOpened();
    }

    /// <summary>The item's NEW mark or read state changed: redraw its row.</summary>
    public void RefreshMarks(SO_InventoryItem item)
    {
        if (!InventoryManager.Exists) return;

        InventoryManager model = InventoryManager.Instance;
        foreach (ItemSlotView slot in activeSlots)
            if (slot.Item == item) slot.SetMarks(model.IsNew(item), model.IsRead(item));
    }

    public void HighlightItem(SO_InventoryItem item)
    {
        foreach (ItemSlotView slot in activeSlots) slot.SetSelected(slot.Item == item);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private bool IsFolded(string zoneId, bool foldable) => foldable && zoneId != null && folded.Contains(zoneId);

    private void ToggleFold(string zoneId)
    {
        if (!folded.Remove(zoneId)) folded.Add(zoneId);
        if (lastModel != null) RefreshList(lastModel);
    }

    private static ItemCategory CategoryOf(int group)
    {
        switch (group)
        {
            case 0: return ItemCategory.Key;
            case 1: return ItemCategory.Component;
            case 2: return ItemCategory.Special;
            default: return ItemCategory.Note;
        }
    }

    /// <summary>No zone catalog (a test scene): just what is carried, as one block.</summary>
    private static List<LedgerZone> CarriedOnly(InventoryManager model)
    {
        var items = new List<LedgerItem>();
        foreach (SO_InventoryItem item in model.GetAllItems())
            if (item != null)
                items.Add(new LedgerItem(item.ItemID, item.ItemName, LedgerModel.GroupOf(item.Category), true,
                                         LedgerModel.RetrievedAt(item.ItemID)));
        return new List<LedgerZone> { new LedgerZone("INVENTORY", "CARRIED", items) };
    }

    private void RefreshConsole()
    {
        if (consoleText == null) return;

        IReadOnlyList<ConsoleComment> log = ConsoleLog.Entries;
        var text = new System.Text.StringBuilder();
        for (int i = Mathf.Max(0, log.Count - consoleLines); i < log.Count; i++)
        {
            if (text.Length > 0) text.Append('\n');
            text.Append(ConsoleFormat.Prefix(log[i].Time)).Append(log[i].Text);
        }
        consoleText.text = text.Length > 0 ? text.ToString() : "> _";
    }

    private async UniTaskVoid CheckScrollNeeded()
    {
        // UniTask's own end of frame: WaitForEndOfFrame(MonoBehaviour) starts a coroutine on this
        // object and throws if it was switched off the same frame.
        await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
        if (itemListContainer is RectTransform content) LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        if (scrollRect != null) scrollRect.vertical = true;
    }

    private void OnSlotClicked(SO_InventoryItem item)
    {
        // Clicking the row that is already selected deselects it and folds the detail pop-up.
        if (InventoryManagerUI.Instance.SelectedItem == item)
        {
            InventoryManagerUI.Instance.ClearSelection();
            return;
        }

        HighlightItem(item);
        InventoryManagerUI.Instance.SelectItem(item);
    }

    // ── Pools ────────────────────────────────────────────────────────────────

    private T Take<T>(Queue<T> pool, T prefab, List<T> active) where T : Component
    {
        T view = pool.Count > 0 ? pool.Dequeue() : prefab != null ? Instantiate(prefab, itemListContainer) : null;
        if (view == null) return null;
        view.gameObject.SetActive(true);
        active.Add(view);
        return view;
    }

    private static void Release<T>(List<T> active, Queue<T> pool) where T : Component
    {
        foreach (T view in active)
        {
            view.gameObject.SetActive(false);
            pool.Enqueue(view);
        }
        active.Clear();
    }

    private void ReturnAllToPool()
    {
        Release(activeSlots, slotPool);
        Release(activeGroupLabels, groupLabelPool);
        Release(activeRows, rowPool);
        Release(activeDividers, dividerPool);
        lines.Clear();
    }
}
