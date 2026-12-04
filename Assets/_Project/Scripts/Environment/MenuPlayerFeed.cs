using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// The monitor that does not rotate: it shows where the player is going to be — the room a new run
/// starts in, or the safe zone of the level a save resumes at.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(MenuMonitorScreen))]
public class MenuPlayerFeed : MonoBehaviour
{
    [Serializable]
    private class SavedPlace
    {
        [Tooltip("levelId of the SO_SaveLevel the save was written at.")]
        public string levelId;
        public Texture picture;
    }

    /// <summary>The feed of the loaded menu room; null when the menu runs without it.</summary>
    public static MenuPlayerFeed Current { get; private set; }

    [Tooltip("Where a new run starts.")]
    [SerializeField] private Texture startPicture;

    [Tooltip("Safe zone of each level a save can resume at.")]
    [SerializeField] private SavedPlace[] savedPlaces = new SavedPlace[0];

    [Tooltip("Length of the burst of static when the picture changes.")]
    [SerializeField, Min(0.02f)] private float staticSeconds = 0.5f;

    private MenuMonitorScreen screen;
    private Texture shown;
    private CancellationTokenSource change;

    private void OnEnable()
    {
        Current = this;
        screen = GetComponent<MenuMonitorScreen>();
        shown = startPicture;
        screen.Show(shown);
        screen.SetStatic(0f);
    }

    private void OnDisable()
    {
        CancelChange();
        if (Current == this) Current = null;
    }

    /// <summary>
    /// The safe zone of that level's save; the starting room when <paramref name="levelId"/> is
    /// empty or has no picture.
    /// </summary>
    public void ShowPlace(string levelId)
    {
        Texture picture = startPicture;
        foreach (SavedPlace place in savedPlaces)
        {
            if (!string.IsNullOrEmpty(levelId) && place.levelId == levelId && place.picture != null)
                picture = place.picture;
        }

        if (picture == shown) return;
        shown = picture;

        CancelChange();
        change = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
        screen.ChangeAsync(picture, staticSeconds, change.Token).Forget();
    }

    private void CancelChange()
    {
        change?.Cancel();
        change?.Dispose();
        change = null;
    }
}
