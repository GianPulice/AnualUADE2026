using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// DEVICE.EXE on the Architect's taskbar: where the module's countdown lives. "--:--" before any
/// module, "M1 14:35" while one runs, "M1 DISARMED" / "M1 FAILED" once it ended. The TEXT of the time
/// turns amber and then red, blinking, with the same stages and pace as the camera feed's readout
/// (<see cref="SO_PlayerCameraFeedConfig"/>); the button itself stays as it is. A failed module stays red.
///
/// A module starting plays its intro on the camera feed first (the banner, the count-up in the
/// middle); this button keeps showing what it showed until the feed hands the readout over
/// (<see cref="PlayerCameraFeed.OnReadoutDocked"/>), so the time is never on screen twice. It also
/// tells the feed where to send it (<see cref="TaskbarDock"/>). With the inventory open the value
/// is hidden: the inventory's own band shows the time.
/// </summary>
[RequireComponent(typeof(TaskbarButtonView))]
public class DeviceTaskButton : MonoBehaviour
{
    [SerializeField] private SO_PlayerCameraFeedConfig feedConfig;

    [Tooltip("Seconds the button flashes when the feed's readout lands on it.")]
    [SerializeField, Min(0f)] private float landingFlashSeconds = 0.6f;

    [SerializeField, Min(0.1f)] private float landingFlashHz = 6f;

    private TaskbarButtonView view;
    private RectTransform rect;
    private ModuleRuntime shown;
    private bool inventoryOpen;
    private float landedAt = -1f;
    private float blinkPhase;
    private Vector2 publishedPoint = new Vector2(-1f, -1f);

    private void Awake()
    {
        view = GetComponent<TaskbarButtonView>();
        rect = (RectTransform)transform;
        PlayerCameraFeed.OnReadoutDocked += HandleReadoutDocked;
        InventoryEvents.OnInventoryToggled += HandleInventoryToggled;
        inventoryOpen = InventoryManagerUI.Exists && InventoryManagerUI.Instance.IsInventoryOpen;
    }

    private void OnDestroy()
    {
        PlayerCameraFeed.OnReadoutDocked -= HandleReadoutDocked;
        InventoryEvents.OnInventoryToggled -= HandleInventoryToggled;
    }

    private void OnEnable() => PublishDock(true);

    private void OnDisable()
    {
        TaskbarDock.ClearDevice();
        publishedPoint = new Vector2(-1f, -1f);
    }

    private void HandleReadoutDocked(ModuleRuntime module)
    {
        shown = module;
        landedAt = Time.unscaledTime;
    }

    private void HandleInventoryToggled(bool open) => inventoryOpen = open;

    private void Update()
    {
        IReadOnlyList<ModuleRuntime> modules = ModuleManager.Exists ? ModuleManager.Instance.GetAllModules() : null;

        // A new session rebuilt the modules: back to nothing.
        if (shown != null && (modules == null || IndexOf(modules, shown) < 0)) shown = null;

        // A module that already ended (its intro never played: it started and finished with the
        // inventory open), or any module when there is no camera feed to play an intro: no hand-over
        // will come, so take it straight.
        ModuleRuntime latest = Latest(modules);
        if (latest != null && latest != shown &&
            (latest.Status != ModuleStatus.Active || !PlayerCameraFeed.IsAvailable))
        {
            shown = latest;
        }

        Render(modules);
    }

    private void LateUpdate() => PublishDock(false);

    private void Render(IReadOnlyList<ModuleRuntime> modules)
    {
        // Worked out first and written once at the end: writing it twice a frame (reset, then set)
        // would rebuild the text and the taskbar canvas every frame.
        UIThemeRole? color = null;
        try { RenderValue(modules, ref color); }
        finally { view.SetValueColor(color); }
    }

    private void RenderValue(IReadOnlyList<ModuleRuntime> modules, ref UIThemeRole? color)
    {
        if (inventoryOpen)
        {
            view.SetValue(null);
            view.SetState(TaskbarButtonState.Normal);
            return;
        }

        if (shown == null)
        {
            view.SetValue(TaskbarText.DeviceValue(string.Empty, DeviceReadoutState.None, 0f, null, null));
            view.SetState(TaskbarButtonState.Normal);
            return;
        }

        string tag = SO_PlayerCameraFeedConfig.ModuleTag(shown, IndexOf(modules, shown));
        DeviceReadoutState state = shown.Status == ModuleStatus.Resolved ? DeviceReadoutState.Disarmed
                                 : shown.Status == ModuleStatus.Exploded ? DeviceReadoutState.Failed
                                 : shown.Status == ModuleStatus.Active ? DeviceReadoutState.Running
                                 : DeviceReadoutState.None;
        string disarmed = feedConfig != null ? feedConfig.DisarmedText : "DISARMED";
        string failed = feedConfig != null ? feedConfig.FailedText : "FAILED";
        view.SetValue(TaskbarText.DeviceValue(tag, state, SO_PlayerCameraFeedConfig.ModuleSeconds(shown), disarmed, failed));

        // The readout just landed: a short flash.
        float now = Time.unscaledTime;
        if (landedAt >= 0f && now - landedAt < landingFlashSeconds)
        {
            view.SetState(TaskbarFlash.IsLit(now - landedAt, landingFlashHz, landingFlashSeconds)
                ? TaskbarButtonState.Flash
                : TaskbarButtonState.Normal);
            return;
        }

        view.SetState(TaskbarButtonState.Normal);

        if (shown.Status == ModuleStatus.Exploded)
        {
            color = UIThemeRole.TimerCritical;
            return;
        }

        int stage = feedConfig != null ? feedConfig.ModuleTimerStage(shown) : 0;
        if (stage == 0 || shown.Status != ModuleStatus.Active)
        {
            blinkPhase = 0f;
            return;
        }

        // From amber on it blinks, faster as the time runs out: the feed readout's pace. The phase
        // is accumulated because the pace keeps changing.
        blinkPhase = Mathf.Repeat(blinkPhase + feedConfig.ReadoutBlinkHz(shown, stage) * Time.unscaledDeltaTime, 1f);
        bool lit = blinkPhase < 0.5f;
        color = !lit ? (UIThemeRole?)null
              : stage >= 2 ? UIThemeRole.TimerCritical
              : UIThemeRole.TimerWarning;
    }

    /// <summary>Tells the feed where this button is (viewport 0..1), when it moved.</summary>
    private void PublishDock(bool force)
    {
        if (rect == null || Screen.width <= 0 || Screen.height <= 0) return;

        // The taskbar is on a Screen Space Overlay canvas: world space is screen pixels.
        Vector3 centre = rect.TransformPoint(rect.rect.center);
        Vector2 point = new Vector2(centre.x / Screen.width, centre.y / Screen.height);
        if (!force && (point - publishedPoint).sqrMagnitude < 1e-8f) return;

        publishedPoint = point;
        TaskbarDock.SetDevice(point);
    }

    /// <summary>The running module, or with none running the last one that ran.</summary>
    private static ModuleRuntime Latest(IReadOnlyList<ModuleRuntime> modules)
    {
        if (modules == null) return null;

        ModuleRuntime active = ModuleManager.Instance.GetActiveModule();
        if (active != null) return active;

        for (int i = modules.Count - 1; i >= 0; i--)
            if (modules[i].HasBeenActivated) return modules[i];
        return null;
    }

    private static int IndexOf(IReadOnlyList<ModuleRuntime> modules, ModuleRuntime module)
    {
        if (modules == null) return -1;
        for (int i = 0; i < modules.Count; i++)
            if (modules[i] == module) return i;
        return -1;
    }
}
