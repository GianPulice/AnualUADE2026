using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Main controller of the inventory UI system.
///
/// Responsibilities:
///   - Handle input (Tab opens; UIStateManager closes it with Tab, see CloseKey)
///   - Enable/disable the mouse cursor
///   - Orchestrate communication between Model and Views through InventoryEvents
///
/// Modules are NOT handled here. This class used to own a parallel copy of the module system
/// (its own list, timers, explosion and session time) that ModuleManager has since replaced;
/// that copy was left behind by a bad merge and stopped compiling once ModuleData was split into
/// data (ModuleData) and runtime state (ModuleRuntime). ModuleManager is the single owner now,
/// and ModuleHUDView subscribes to ModuleEvents on its own — it needs nothing from here.
///
/// It does NOT manipulate UI directly.
/// It does NOT contain business logic (that is InventoryManager).
/// </summary>

public class InventoryManagerUI : Singleton<InventoryManagerUI>, IModalUI
{
    // -- IModalUI -------------------
    public string ModalId => "Inventory";
    public ModalCloseKey CloseKey => ModalCloseKey.Tab;   // ESC over it opens the pause menu instead
    public bool BlocksPause   => false;   // Pause is a global overlay: it can open on top of the inventory

    // The world keeps running while you read your inventory. Checking your bag is not a time-out:
    // freezing everything turned it into a free pause the player could take mid-chase, and a
    // survival horror that stops the monster whenever you open a menu has no tension in the menu.
    // Player INPUT is still blocked while it is open — that comes from the modal stack
    // (PauseManager.IsGameplayInputBlocked), not from timeScale, so nothing here has to change for
    // it. Module timers and the Nemesis carry on, which is the point.
    public bool PausesGame    => false;
    // TAB closes the whole inventory in one press, selection included (CloseInventory folds the
    // detail and the doc panel). Also what UIStateManager.CloseAll calls, which needs it shut.
    public void RequestClose() => CloseInventory();

    [Header("Views")]
    [SerializeField] private LedgerListView inventoryView;
    [SerializeField] private ItemDetailView itemDetailView;
    [SerializeField] private InventoryTabPanelAnimator panelAnimator;

    // -- Internal state -------------------

    private bool isInventoryOpen = false;

    private SO_InventoryItem selectedItem = null;

    // -- Unity -------------------

    void Awake()
    {
        CreateSingleton(false);

        // In Awake, not with the rest in Start: a capture is never a moment to have the bag open,
        // so this has to be hooked before anything can raise it.
        PlayerEvents.OnPlayerCaptured += HandlePlayerCaptured;
    }

    void Start()
    {
        SubscribeToEvents();
        InitializeViews();
    }

    void Update()
    {
        HandleInput();
    }

    void OnDestroy()
    {
        PlayerEvents.OnPlayerCaptured -= HandlePlayerCaptured;
        UnsubscribeFromEvents();
    }

    // ------------------ Initialization ------------------

    private void InitializeViews()
    {
        inventoryView?.SetVisible(false);
        itemDetailView?.ShowEmpty();
    }

    private void SubscribeToEvents()
    {
        InventoryEvents.OnItemAdded += HandleItemAdded;
        InventoryEvents.OnItemRemoved += HandleItemRemoved;
        InventoryEvents.OnItemSelected += HandleItemSelected;
        LedgerEvents.OnLedgerChanged += RefreshItemList;
    }

    private void UnsubscribeFromEvents()
    {
        InventoryEvents.OnItemAdded -= HandleItemAdded;
        InventoryEvents.OnItemRemoved -= HandleItemRemoved;
        InventoryEvents.OnItemSelected -= HandleItemSelected;
        LedgerEvents.OnLedgerChanged -= RefreshItemList;
    }

    // ------------------ Input ------------------

    private void HandleInput()
    {
        // Only OPENING lives here (Player/Inventory: Tab / Select). Closing is UIStateManager's
        // (UI/Close -> RequestClose), the same key and the same path as every other UI, so one TAB
        // can never close one screen and toggle another.

        if (!GameInput.InventoryPressed) return;
        if (ScreenManager.IsInputLocked) return;
        if (isInventoryOpen) return;

        // The TAB that just closed a note or a panel is the same TAB read here: without this the
        // inventory would open the frame the other UI closed.
        if (UIStateManager.Exists && UIStateManager.Instance.ClosedByKeyThisFrame) return;

        // Not while captured. The original reason was that opening a menu froze the Nemesis
        // mid-capture — it could not finish its grace period and get back to Patrolling — for
        // as long as the inventory stayed open; that one is gone now that the inventory does
        // not touch timeScale. The guard stays for the plainer reason: being grabbed is not a
        // moment the player gets to go rummaging through their bag.
        // Nor while lying on the floor or getting up.
        if (PlayerRegistry.Current != null && PlayerRegistry.Current.IsImmobilized) return;

        // Nor from inside a hiding spot, nor half way into one (hiding spec §6). Two reasons,
        // and the second is the one that matters: the inventory is a full-screen modal that
        // takes the camera away, and the whole point of being in the locker is watching the
        // gap for the monster walking past. A menu there is a blindfold the player asked for
        // by accident.
        if (PlayerRegistry.Current != null &&
            (PlayerRegistry.Current.IsHidden || PlayerRegistry.Current.IsHidingTransition)) return;

        // Only opens if there is no other modal on top (pause, panel, doc...).
        if (UIStateManager.Exists && UIStateManager.Instance.IsAnyModalOpen) return;
        OpenInventory();
    }

    // -- Open / Close --------------------

    /// <summary>
    /// Opens the inventory:
    ///   - Cursor enabled and visible
    ///   - List refreshed
    ///   - Nothing selected: the player picks an item by hand, and only then the detail pop-up unfolds
    /// </summary>
    public void OpenInventory()
    {
        if (isInventoryOpen) return;

        isInventoryOpen = true;

        // The UIStateManager takes care of Time.timeScale and the cursor.
        if (UIStateManager.Exists) UIStateManager.Instance.Push(this);

        // Show and populate the view
        if (panelAnimator != null) panelAnimator.Open();
        else inventoryView?.SetVisible(true);
        RefreshItemList();

        // What changed in the ledger since it was last open sweeps once (a new zone, items
        // retrieved or lost to a capture).
        inventoryView?.PlayUpdateSweep();

        // Clean slate: no leftover highlight and the pop-up folded.
        ClearSelection();

        if (AudioManager.Exists) AudioManager.Instance.PlaySFX("sfx_abrir_inventario");

        InventoryEvents.InventoryToggled(true);
    }

    /// <summary>
    /// Closes the inventory:
    ///   - Cursor disabled (back to the gameplay state)
    ///   - Stop the recording audio if it was playing
    /// </summary>
    public void CloseInventory()
    {
        if (!isInventoryOpen) return;

        // The doc panel lives inside LAYOUT, so it vanishes with it; ShowEmpty() below also folds
        // it, so its own state does not say "showing" and bring it back on the next open.
        isInventoryOpen = false;
        selectedItem = null;

        // The UIStateManager restores Time.timeScale and the cursor when the stack becomes empty.
        if (UIStateManager.Exists) UIStateManager.Instance.Pop(this);

        if (panelAnimator != null) panelAnimator.Close();
        else inventoryView?.SetVisible(false);
        itemDetailView?.ShowEmpty();

        // Stop the recording audio
        //  itemDetailView?.StopAudio();

        if (AudioManager.Exists) AudioManager.Instance.PlaySFX("sfx_cerrar_inventario");

        InventoryEvents.InventoryToggled(false);
    }

    // ── Item selection ────────────────────────────────────────────────────────

    /// <summary>
    /// Called by ItemSlotView when the player clicks an item.
    /// Notifies the Views through the event.
    /// </summary>
    public void SelectItem(SO_InventoryItem item)
    {
        if (item == null) return;
        selectedItem = item;

        // Selecting it is looking at it: no longer NEW, and a note is read the moment it is
        // selected — a Text note shows its doc on the spot, there is nothing further to open.
        // InventoryManager.MarkRead ignores anything that is not a Note.
        if (InventoryManager.Exists)
        {
            InventoryManager.Instance.MarkSeen(item);
            InventoryManager.Instance.MarkRead(item);
        }
        inventoryView?.RefreshMarks(item);

        InventoryEvents.ItemSelected(item);
    }

    // -- Event handlers --------------------

    private void HandleItemAdded(SO_InventoryItem item)
    {
        RefreshItemList();
    }

    private void HandleItemRemoved(SO_InventoryItem item)
    {
        RefreshItemList();

        // If the removed item was the selected one, clear the detail panel
        if (selectedItem == item)
        {
            ClearSelection();
        }
    }

    private void HandleItemSelected(SO_InventoryItem item)
    {
        itemDetailView?.ShowDetail(item);
    }

    /// <summary>
    /// Grabbed with the bag open (the inventory does not pause, so the Nemesis can get there):
    /// shut it at once. Opening is already refused while captured, this covers it being open first.
    /// </summary>
    private void HandlePlayerCaptured(PlayerStateManager player) => CloseInventory();

    /// <summary>
    /// Drops the selection: no highlighted row, pop-up folded. Called by clicking the
    /// selected row again and by the doc panel's X. The doc panel belongs to the selected item,
    /// so the null selection folds it too (ItemDetailView.ShowEmpty).
    /// </summary>
    public void ClearSelection()
    {
        selectedItem = null;

        InventoryEvents.ItemSelected(null);

        inventoryView?.HighlightItem(null);
    }

    // -- Helpers --------------------

    private void RefreshItemList()
    {
        if (!isInventoryOpen) return;
        if (!InventoryManager.Exists) return;
        inventoryView?.RefreshList(InventoryManager.Instance);
    }

    // -- State accessors --------------------

    public bool IsInventoryOpen => isInventoryOpen;
    public SO_InventoryItem SelectedItem => selectedItem;
}
