using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A ledger line for an item the player is not carrying: still AWAITING (the Architect knows it is
/// there), or RETRIEVED and since used up. Not selectable — only carried items open their detail
/// (<see cref="ItemSlotView"/>). Same layout as the carried row, so the columns line up.
/// </summary>
public class LedgerRowView : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI label;
    [SerializeField] private Image icon;
    [SerializeField] private int rowCharWidth = 40;
    [SerializeField] private UIThemeRole awaitingRole = UIThemeRole.TextMuted;
    [SerializeField] private UIThemeRole retrievedRole = UIThemeRole.TextSecondary;
    [SerializeField] private Color awaitingIconColor = new Color(1f, 1f, 1f, 0.15f);
    [SerializeField] private Color retrievedIconColor = new Color(0.45f, 0.45f, 0.45f);

    private UIThemeApplier labelTheme;

    public string ItemId { get; private set; }
    public LedgerRowSweep Sweep => GetComponent<LedgerRowSweep>();

    public void Setup(LedgerRow row, Sprite itemIcon)
    {
        ItemId = row.ItemId;

        string left = row.Number.ToString("00") + " " + InventoryTextFormat.MachineName(row.Text);
        label.text = InventoryTextFormat.DotLeader(left, LedgerText.Status(row.Retrieved, false, row.Seconds), rowCharWidth);

        if (labelTheme == null) label.TryGetComponent(out labelTheme);
        if (labelTheme != null) labelTheme.SetRole(row.Retrieved ? retrievedRole : awaitingRole);

        if (icon != null)
        {
            icon.sprite = itemIcon;
            icon.enabled = itemIcon != null;
            icon.color = row.Retrieved ? retrievedIconColor : awaitingIconColor;
        }
    }
}
