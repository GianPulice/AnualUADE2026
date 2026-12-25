using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// A monitor that does not rotate and stands for a menu option. At rest it shows some other place;
/// once its option is picked it cuts, under a burst of static, to where the player is going to be,
/// with the player in it: the room a new run starts in (New Game), or the safe zone of the level a
/// save resumes at (Load Game). With no save the Load Game one shows nothing but static.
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

        [Tooltip("The safe zone, with the player in it.")]
        public Texture picture;
    }

    private static readonly Dictionary<EMenuOption, MenuPlayerFeed> Loaded = new Dictionary<EMenuOption, MenuPlayerFeed>();

    /// <summary>Domain reload may be disabled: drops monitors left over from the previous run.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Loaded.Clear();

    [Tooltip("The menu option this monitor stands for: New Game or Load Game.")]
    [SerializeField] private EMenuOption role = EMenuOption.NewGame;

    [Tooltip("Another place, shown until the option is picked. Better one the rotating monitors never " +
             "show, so it is not on two screens at once.")]
    [SerializeField] private Texture idlePicture;

    [Tooltip("New Game: the room a new run starts in, with the player in it.")]
    [SerializeField] private Texture startPicture;

    [Tooltip("Load Game: safe zone of each level a save can resume at.")]
    [SerializeField] private SavedPlace[] savedPlaces = new SavedPlace[0];

    [Tooltip("Length of the burst of static when the picture changes.")]
    [SerializeField, Min(0.02f)] private float staticSeconds = 0.5f;

    private MenuMonitorScreen screen;
    // Where the player is going, with the player in it; null = nowhere (Load Game with no save).
    private Texture place;
    private bool picked;
    // What is on screen; null while it shows nothing but static.
    private Texture shown;
    private CancellationTokenSource change;

    /// <summary>The loaded monitor for that option; null when the menu runs without the room.</summary>
    public static MenuPlayerFeed For(EMenuOption role) =>
        Loaded.TryGetValue(role, out MenuPlayerFeed feed) ? feed : null;

    // With nowhere to go there is nothing to stand for: static.
    private Texture Wanted => place == null ? null : picked ? place : idlePicture;

    private void OnEnable()
    {
        Loaded[role] = this;
        screen = GetComponent<MenuMonitorScreen>();

        // Load Game waits in static until the menu says which save there is.
        place = role == EMenuOption.LoadGame ? null : startPicture;
        picked = false;
        shown = Wanted;
        screen.Show(shown);
        screen.SetStatic(shown == null ? 1f : 0f);
    }

    private void OnDisable()
    {
        CancelChange();
        if (For(role) == this) Loaded.Remove(role);
    }

    /// <summary>Load Game: where that level's save resumes; none when <paramref name="levelId"/> is empty.</summary>
    public void ShowPlace(string levelId)
    {
        place = null;
        foreach (SavedPlace saved in savedPlaces)
        {
            if (!string.IsNullOrEmpty(levelId) && saved.levelId == levelId && saved.picture != null)
                place = saved.picture;
        }
        ChangeTo(Wanted);
    }

    /// <summary>Picked: the player in their place. Not picked: the other place again.</summary>
    public void ShowPlayer(bool show)
    {
        picked = show;
        ChangeTo(Wanted);
    }

    private void ChangeTo(Texture picture)
    {
        if (picture == shown) return;
        Texture before = shown;
        shown = picture;
        CancelChange();

        if (picture == null)
        {
            screen.SetStatic(1f);
            return;
        }

        // Out of full static there is nothing to cover: the picture just clears up.
        if (before == null)
        {
            screen.Show(picture);
            screen.SetStatic(0f);
            return;
        }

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
