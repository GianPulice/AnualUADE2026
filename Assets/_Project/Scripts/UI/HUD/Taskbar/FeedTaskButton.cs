using UnityEngine;

/// <summary>
/// FEED_03 on the Architect's taskbar: the camera he is watching the player through, pushed in while
/// it is the app in front. LEDGER.EXE (the inventory) open puts the ledger in front instead. While a
/// cinematic's security camera is on the air the button takes that camera's name
/// (<see cref="SecurityCameraFeed.TaskbarName"/>, FEED_1_12...), and FEED_03 again once it is off.
/// </summary>
[RequireComponent(typeof(TaskbarButtonView))]
public class FeedTaskButton : MonoBehaviour
{
    [Tooltip("The button's name on the player's own camera.")]
    [SerializeField] private string defaultName = "FEED_03";

    private TaskbarButtonView view;

    private void Awake()
    {
        view = GetComponent<TaskbarButtonView>();
        InventoryEvents.OnInventoryToggled += HandleInventoryToggled;

        bool open = InventoryManagerUI.Exists && InventoryManagerUI.Instance.IsInventoryOpen;
        HandleInventoryToggled(open);
    }

    private void OnDestroy() => InventoryEvents.OnInventoryToggled -= HandleInventoryToggled;

    private void Update()
    {
        SecurityCameraFeed feed = SecurityCameraFeed.OnAir;
        string shown = feed != null && !string.IsNullOrEmpty(feed.TaskbarName) ? feed.TaskbarName : defaultName;
        view.SetLabel(shown);
    }

    private void HandleInventoryToggled(bool open) =>
        view.SetState(open ? TaskbarButtonState.Normal : TaskbarButtonState.Pressed);
}
