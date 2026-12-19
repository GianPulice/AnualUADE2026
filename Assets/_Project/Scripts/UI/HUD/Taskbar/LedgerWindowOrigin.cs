using UnityEngine;

/// <summary>
/// Marks where LEDGER.EXE's window comes out of: put it on the LEDGER.EXE button of the Architect's
/// taskbar. The inventory window grows out of it and shrinks back into it
/// (<see cref="InventoryTabPanelAnimator"/>, window style). Its one job is to say where it is.
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class LedgerWindowOrigin : MonoBehaviour
{
    private void OnEnable() => TaskbarDock.SetLedgerOrigin(transform as RectTransform);
    private void OnDisable() => TaskbarDock.ClearLedgerOrigin(transform as RectTransform);
}
