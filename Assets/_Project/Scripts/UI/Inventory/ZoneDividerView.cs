using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The line that opens a zone's block in the ledger: "[-] ZONE_02 - THE BASEMENT ...... 03/07".
/// Clicking it folds or unfolds the zone, but only once more than one zone is discovered (from
/// Zona 2 on): with a single zone there is no [-] and nothing to click.
/// </summary>
public class ZoneDividerView : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI label;
    [SerializeField] private Button foldButton;
    [SerializeField] private int rowCharWidth = 40;

    private Action<string> onToggle;

    public string ZoneId { get; private set; }
    public LedgerRowSweep Sweep => GetComponent<LedgerRowSweep>();

    private void Awake()
    {
        if (foldButton != null) foldButton.onClick.AddListener(HandleClick);
    }

    private void OnDestroy()
    {
        if (foldButton != null) foldButton.onClick.RemoveListener(HandleClick);
    }

    public void Setup(LedgerRow header, bool foldable, bool folded, Action<string> toggle)
    {
        ZoneId = header.ZoneId;
        onToggle = toggle;

        string mark = foldable ? (folded ? "[+] " : "[-] ") : string.Empty;
        string left = mark + header.ZoneId + " - " + header.Text;
        label.text = InventoryTextFormat.DotLeader(left, LedgerText.Count(header.RetrievedCount, header.Total), rowCharWidth);

        if (foldButton != null) foldButton.interactable = foldable;
    }

    private void HandleClick() => onToggle?.Invoke(ZoneId);
}
