using UnityEngine;

/// <summary>
/// LEDGER.EXE on the Architect's taskbar (the inventory): pushed in while it is open; when the
/// player picks something up it flashes, then keeps a big "+" badge until the ledger is next opened.
/// A "+" and not a count: it only says there is something new to look at, however many things.
/// The "+ ITEM" line of the interaction feed still says which item it was; this only says the
/// ledger changed.
/// </summary>
[RequireComponent(typeof(TaskbarButtonView))]
public class LedgerTaskButton : MonoBehaviour
{
    [Tooltip("Seconds the button flashes after a pickup.")]
    [SerializeField, Min(0f)] private float flashSeconds = 1.5f;

    [Tooltip("Flashes per second.")]
    [SerializeField, Min(0.1f)] private float flashHz = 4f;

    // Not serialized on purpose: the prefab kept an old "+1" that outranked any new default.
    private const string Badge = "+";

    private TaskbarButtonView view;
    private bool open;
    private float flashStart = -1f;

    private void Awake()
    {
        view = GetComponent<TaskbarButtonView>();
        InventoryEvents.OnInventoryToggled += HandleInventoryToggled;
        InventoryEvents.OnItemAdded += HandleItemAdded;

        open = InventoryManagerUI.Exists && InventoryManagerUI.Instance.IsInventoryOpen;
        view.SetBadge(null);
    }

    private void OnDestroy()
    {
        InventoryEvents.OnInventoryToggled -= HandleInventoryToggled;
        InventoryEvents.OnItemAdded -= HandleItemAdded;
    }

    private void HandleInventoryToggled(bool isOpen)
    {
        open = isOpen;
        if (!open) return;

        // Looking at the ledger clears what it was calling about.
        flashStart = -1f;
        view.SetBadge(null);
    }

    private void HandleItemAdded(SO_InventoryItem item)
    {
        if (open) return;
        flashStart = Time.unscaledTime;
    }

    private void Update()
    {
        if (open)
        {
            view.SetState(TaskbarButtonState.Pressed);
            return;
        }

        if (flashStart >= 0f)
        {
            float elapsed = Time.unscaledTime - flashStart;
            if (elapsed < flashSeconds)
            {
                view.SetState(TaskbarFlash.IsLit(elapsed, flashHz, flashSeconds)
                    ? TaskbarButtonState.Flash
                    : TaskbarButtonState.Normal);
                return;
            }

            flashStart = -1f;
            view.SetBadge(Badge);
        }

        view.SetState(TaskbarButtonState.Normal);
    }
}
