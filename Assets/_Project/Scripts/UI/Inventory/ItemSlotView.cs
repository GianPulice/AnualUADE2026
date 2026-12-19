using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// VIEW of a single item row in the inventory list.
///
/// Responsibilities:
///   - Show the icon, name and color dot for the category
///   - Show the red left border when selected
///   - Mark the row NEW until the player has looked at the item, and grey out a note already read
///   - Notify the Controller of the click through a callback
///
/// <b>The selection visual is the animated Filled Horizontal sweep, on purpose.</b> A later pass
/// replaced it with a static 2px bar + tinted background, but that version painted two Images
/// (SelectionBar / RowBackground) that the InventoryItem prefab never had, so with the prefab as
/// authored nothing was highlighted at all and the list stopped reading as selectable. If that
/// design is picked up again, add and wire those two nodes in the prefab FIRST.
/// </summary>
public class ItemSlotView : MonoBehaviour,IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private SO_ItemCategoryConfig categoryConfig;
    // ── Serialized ────────────────────────────────────────────────────────────
    [Header("UI")]
    [SerializeField] private Button selectButton;
    [SerializeField] private TextMeshProUGUI itemNameText;
    [SerializeField] private Image iconImage;
    [SerializeField] private Image iconBackground;

    [Header("Row layout")]
    [Tooltip("Total character width of the row. Only lines up with a monospaced font " +
             "(ShareTechMono). Tune it to the real width of the list panel.")]
    [SerializeField] private int rowCharWidth = 28;

    [Header("Selected Fill")]
    [SerializeField] private Image selectionFillImage; // Filled Horizontal
    [SerializeField] private float fillDuration = 0.45f;
    [SerializeField] private float alphaDuration = 0.15f;
    [SerializeField] private float emptyMultiplier = 2.2f;

    [Header("Colors")]
    [SerializeField] private Color idleFillColor = Color.clear;
    [SerializeField] private Color selectedFillColor = Color.white;

    [Header("Marks")]
    [Tooltip("The NEW tag on an item picked up and not yet looked at.")]
    [SerializeField] private Color newTagColor = new Color(1f, 0.6f, 0f);
    [Tooltip("Text of a note already read: greyed, so it reads as done at a glance. A theme role " +
             "and not a color, because the text carries a UIThemeApplier that repaints it every " +
             "time the row is enabled; the unread look is the role that applier was authored with.")]
    [SerializeField] private UIThemeRole readTextRole = UIThemeRole.TextMuted;
    [Tooltip("Icon of a note already read.")]
    [SerializeField] private Color readIconColor = new Color(0.45f, 0.45f, 0.45f);
    // ── State ─────────────────────────────────────────────────────────────────

    private Action<SO_InventoryItem> onClicked;

    private bool isHovering;
    private bool isSelected;

    private float currentFill;
    private float targetFill;

    private float currentAlpha;
    private float targetAlpha;

    // What the row label is built from, so a mark can change without a full Setup.
    private int rowIndex;
    private float? retrievedClock;

    // The name text's theme applier, and the role the prefab gave it: the unread look.
    private UIThemeApplier nameTheme;
    private UIThemeRole unreadTextRole;

    public SO_InventoryItem Item { get; private set; }

    // ── Unity ─────────────────────────────────────────────────────────────────

    void Awake()
    {
        if (selectButton != null)
        {
            selectButton.onClick.AddListener(OnButtonClicked);

            // Rows are instantiated at runtime, so UICanvasSounds never sees them.
            UISelectableSound sound = selectButton.GetComponent<UISelectableSound>();
            if (sound == null) sound = selectButton.gameObject.AddComponent<UISelectableSound>();
            sound.Configure(UISounds.Hover, UISounds.ItemSelect);
        }

        if (selectionFillImage != null)
        {
            currentFill = 0f;
            currentAlpha = 0f;
            selectionFillImage.fillAmount = 0f;
            selectionFillImage.color = idleFillColor;
        }
    }

    void OnDestroy()
    {
        selectButton?.onClick.RemoveListener(OnButtonClicked);
    }
    private void Update()
    {
        TickVisuals();
    }

    // ── Public API ────────────────────────────────────────────────────────────

    /// <summary>
    /// Configures the slot with an item, its row number and the click callback.
    /// Called by LedgerListView when refreshing the list.
    /// </summary>
    public void Setup(SO_InventoryItem item, int index, Action<SO_InventoryItem> clickCallback,
                      bool isNew, bool isRead, float? retrievedAt = null)
    {
        Item = item;
        retrievedClock = retrievedAt;
        onClicked = clickCallback;

        var visuals = categoryConfig.Get(item.Category);

        rowIndex = index;
        SetMarks(isNew, isRead);
        iconImage.sprite = item.ItemIcon;
        iconBackground.color = visuals.BackgroundColor;

        ApplyButtonColor(visuals.MainColor);
        SetFillColor(visuals.ButtonColor);

        ResetVisualState();
    }

    /// <summary>
    /// Redraws the row for its NEW / read state: a NEW tag before the category tag, and the text
    /// and icon grey once the note has been read. Pooled rows come back with whatever the last item
    /// left, so every state is set explicitly.
    /// </summary>
    public void SetMarks(bool isNew, bool isRead)
    {
        itemNameText.text = BuildRowLabel(Item, rowIndex, isNew);
        SetTextRead(isRead);
        iconImage.color = isRead ? readIconColor : Color.white;
    }

    /// <summary>
    /// Greys the text through its <see cref="UIThemeApplier"/>, never by writing its color. The
    /// applier repaints the text on every OnEnable and a pooled row is re-enabled on every refresh,
    /// so a color written directly lasted until the list was rebuilt: the note went grey when it
    /// was read and came back white the next time the inventory opened.
    /// </summary>
    private void SetTextRead(bool isRead)
    {
        // Resolved on first use, so it does not depend on this row's Awake having run.
        if (nameTheme == null)
        {
            if (!itemNameText.TryGetComponent(out nameTheme)) return;
            unreadTextRole = nameTheme.Role;
        }

        nameTheme.SetRole(isRead ? readTextRole : unreadTextRole);
    }

    private void ResetVisualState()
    {
        isHovering = false;
        isSelected = false;

        currentFill = 0f;
        targetFill = 0f;

        currentAlpha = 0f;
        targetAlpha = 0f;

        if (selectionFillImage != null)
        {
            selectionFillImage.fillAmount = 0f;

            Color c = selectionFillImage.color;
            c.a = 0f;
            selectionFillImage.color = c;
        }
    }
    public void SetSelected(bool selected)
    {
        isSelected = selected;

        if (isSelected)
        {
            targetFill = 1f;
            targetAlpha = 1f;

            if (selectionFillImage != null)
                selectionFillImage.color = selectedFillColor;
        }
        else
        {
            targetFill = isHovering ? 1f : 0f;
            targetAlpha = isHovering ? 1f : 0f;

            if (selectionFillImage != null)
                selectionFillImage.color = idleFillColor;
        }
    }

    public void SetFillColor(Color color)
    {
        idleFillColor = color;
        selectedFillColor = color;

        if (!isSelected && selectionFillImage != null)
            selectionFillImage.color = color;
    }

    public void CancelHover()
    {
        isHovering = false;

        if (!isSelected)
            targetFill = 0f;
    }

    // -- POINTER EVENTS ---------------------------
    public void OnPointerEnter(PointerEventData eventData)
    {
        if (selectButton == null || !selectButton.interactable)
            return;

        isHovering = true;

        if (!isSelected)
        {
            targetFill = 1f;

            if (selectionFillImage != null)
                selectionFillImage.color = idleFillColor;
        }
        targetAlpha = 1f;
        targetFill = 1f;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isHovering = false;

        if (!isSelected)
            targetFill = 0f;
        targetAlpha = isSelected ? 1f : 0f;
        targetFill = isSelected ? 1f : 0f;
    }

    // ── Private ───────────────────────────────────────────────────────────────

    private void TickVisuals()
    {
        if (selectionFillImage == null)
            return;

        float speed = 1f / fillDuration;

        if (targetFill < currentFill)
            speed *= emptyMultiplier;

        currentFill = Mathf.MoveTowards(
            currentFill,
            targetFill,
            speed * Time.unscaledDeltaTime
        );

        selectionFillImage.fillAmount = currentFill;
        float alphaSpeed = 1f / alphaDuration;

        currentAlpha = Mathf.MoveTowards(
            currentAlpha,
            targetAlpha,
            alphaSpeed * Time.unscaledDeltaTime
        );

        Color c = selectionFillImage.color;
        c.a = currentAlpha;
        selectionFillImage.color = c;
    }

    public void OnButtonClicked()
    {
        onClicked?.Invoke(Item);
    }

    /// <summary>
    /// Builds the ledger row: "03 MECHANICAL_CORE ...... RETRIEVED 02:14", with NEW in place of
    /// RETRIEVED (in its color) until the player selects it. The group header already says the
    /// category. Depends on the monospaced font — see InventoryTextFormat.
    /// </summary>
    private string BuildRowLabel(SO_InventoryItem item, int index, bool isNew)
    {
        string left  = index.ToString("00") + " " + InventoryTextFormat.MachineName(item.ItemName);
        string right = LedgerText.Status(true, isNew, retrievedClock);
        string row = InventoryTextFormat.DotLeader(left, right, rowCharWidth);
        if (!isNew) return row;

        // Padded as plain text so the columns line up, then the word is colored. The item name can
        // contain "NEW", so only the one in the status column is touched.
        int at = row.LastIndexOf(right, StringComparison.Ordinal);
        if (at < 0) return row;

        return row.Substring(0, at) +
               "<color=#" + ColorUtility.ToHtmlStringRGB(newTagColor) + ">" + NewTag + "</color>" +
               row.Substring(at + NewTag.Length);
    }

    private const string NewTag = "NEW";

    private void ApplyButtonColor(Color color)
    {
        if (selectButton == null) return;

        ColorBlock cb = selectButton.colors;

        cb.normalColor = color;
        cb.highlightedColor = color;
        cb.pressedColor = color;
        cb.selectedColor = color;
        cb.disabledColor = Color.gray;

        selectButton.colors = cb;
    }

}

