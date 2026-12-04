using UnityEngine;

/// <summary>
/// Stops drawing some objects of the menu room while the camera is at one view. It waits a moment
/// each way, so they go and come back when the camera is near them or already away, not in the
/// middle of the starting shot. Only the renderers are turned off: poses and animations go on.
/// </summary>
[DisallowMultipleComponent]
public class MenuViewHider : MonoBehaviour
{
    [SerializeField] private EMenuView view = EMenuView.Settings;

    [SerializeField] private GameObject[] targets = new GameObject[0];

    [Tooltip("Seconds after leaving for the view before they disappear.")]
    [SerializeField, Min(0f)] private float hideDelay = 0.45f;

    [Tooltip("Seconds after leaving the view before they show again.")]
    [SerializeField, Min(0f)] private float showDelay = 0.9f;

    private bool hidden;
    private bool wanted;
    private float changeAt;

    private void OnEnable()
    {
        wanted = false;
        Apply(false);
    }

    private void OnDisable() => Apply(false);

    private void LateUpdate()
    {
        MenuCameraDirector director = MenuCameraDirector.Current;
        bool atView = director != null && director.View == view;

        // Unscaled: Settings pauses the game.
        if (atView != wanted)
        {
            wanted = atView;
            changeAt = Time.unscaledTime + (atView ? hideDelay : showDelay);
        }

        if (hidden != wanted && Time.unscaledTime >= changeAt) Apply(wanted);
    }

    private void Apply(bool hide)
    {
        hidden = hide;
        foreach (GameObject target in targets)
        {
            if (target == null) continue;
            foreach (Renderer item in target.GetComponentsInChildren<Renderer>(true))
                item.forceRenderingOff = hide;
        }
    }
}
