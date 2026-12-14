using UnityEngine;

/// <summary>
/// The UI the menu room draws over itself: the names of the options on their monitors
/// (<see cref="MenuMonitorCaption"/>) and the key hint. It is there only while the camera rests at
/// the starting view, where the options take clicks: it fades out while the camera travels, while
/// another view is up (Settings, the save slots) and while the screen is changing.
///
/// Goes on a Screen Space - Overlay canvas with no GraphicRaycaster: it never takes a click, the
/// things of the room do. Its sorting order keeps it under the menu's own canvases.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CanvasGroup))]
public class MenuRoomOverlay : MonoBehaviour
{
    [SerializeField, Min(0.01f)] private float fadeSeconds = 0.25f;

    private CanvasGroup group;

    private static bool Shown
    {
        get
        {
            MenuCameraDirector director = MenuCameraDirector.Current;
            return director != null && !director.IsMoving && director.View == EMenuView.Home &&
                   !ScreenManager.IsInputLocked;
        }
    }

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;
        group.alpha = 0f;
    }

    private void Update()
    {
        // Unscaled: Settings pauses the game.
        group.alpha = Mathf.MoveTowards(group.alpha, Shown ? 1f : 0f, Time.unscaledDeltaTime / fadeSeconds);
    }
}
