using System.Threading;
using Cysharp.Threading.Tasks;

/// <summary>
/// What the main menu asks of the room behind it: go to a view, with the menu out of the way while
/// the camera is not at the starting one, and show on the fixed monitor where the player will be.
/// A menu opened without the room does nothing here and works as a plain menu.
/// </summary>
public class MainMenuRoom
{
    private readonly MainMenuView view;
    private readonly SaveSlotsController slots;

    public MainMenuRoom(MainMenuView view, SaveSlotsController slots)
    {
        this.view = view;
        this.slots = slots;
    }

    /// <summary>True once the room scene is loaded; without it the menu works as a plain menu.</summary>
    public bool IsLoaded => MenuCameraDirector.Current != null;

    /// <summary>True while the camera is travelling: nothing may start meanwhile.</summary>
    public bool IsMoving => MenuCameraDirector.Current != null && MenuCameraDirector.Current.IsMoving;

    public async UniTask GoToAsync(EMenuView target, CancellationToken token)
    {
        MenuCameraDirector director = MenuCameraDirector.Current;
        if (director == null) return;

        // Back home the buttons return once the camera has arrived, not before.
        if (target != EMenuView.Home) view.SetMenuVisible(false);
        await director.MoveToAsync(target, token);
        if (target == EMenuView.Home) view.SetMenuVisible(true);
    }

    public void ShowMenu() => view.SetMenuVisible(true);

    /// <summary>
    /// The Load Game monitor shows the safe zone of that level's save. Empty = a new run, which the
    /// New Game monitor always shows: nothing changes.
    /// </summary>
    public void ShowPlace(string levelId)
    {
        if (string.IsNullOrEmpty(levelId)) return;
        ShowOnLoadMonitor(levelId);
    }

    /// <summary>
    /// Both monitors back to their empty places: the Load Game one shows where the player is now
    /// (the last save played, else any save, else static).
    /// </summary>
    public void ShowWherePlayerIs()
    {
        MenuPlayerFeed newGame = MenuPlayerFeed.For(EMenuOption.NewGame);
        if (newGame != null) newGame.ShowPlayer(false);

        ShowOnLoadMonitor(LatestSaveLevel());
        MenuPlayerFeed load = MenuPlayerFeed.For(EMenuOption.LoadGame);
        if (load != null) load.ShowPlayer(false);
    }

    /// <summary>The monitor of the option just picked shows the player in its place.</summary>
    public void ShowPlayerIn(EMenuOption option)
    {
        MenuPlayerFeed feed = MenuPlayerFeed.For(option);
        if (feed != null) feed.ShowPlayer(true);
    }

    private static void ShowOnLoadMonitor(string levelId)
    {
        MenuPlayerFeed feed = MenuPlayerFeed.For(EMenuOption.LoadGame);
        if (feed != null) feed.ShowPlace(levelId);
    }

    private string LatestSaveLevel()
    {
        if (TryGetLevel(SaveGame.LastPlayedSlot, out string level)) return level;

        int count = slots != null ? slots.SlotCount : 0;
        for (int slot = 1; slot <= count; slot++)
            if (TryGetLevel(slot, out level)) return level;

        return null;
    }

    private static bool TryGetLevel(int slot, out string levelId)
    {
        levelId = null;
        if (slot == SaveGame.NoSlot || !SaveGame.TryReadSlot(slot, out SaveData data) || data.resolved) return false;

        levelId = data.levelId;
        return true;
    }
}
