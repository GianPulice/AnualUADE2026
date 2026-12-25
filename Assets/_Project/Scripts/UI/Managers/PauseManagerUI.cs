using Cysharp.Threading.Tasks;
using UnityEngine;

public class PauseManagerUI : BaseScreenController<PauseView, EmptyScreenModel>, IModalUI
{
    [Header("Architecture (MVC)")]
    [Tooltip("We need the event channel to exit correctly to the Main Menu")]
    [SerializeField] private ScreenEventChannel screenChannel;

    private bool _isTransitioning;   // An ApplyRequestedState loop is running.
    private bool _wantsOpen;         // Latest state PauseManager asked for.
    private bool _isOpen;            // State the menu is in (or fading towards).
    private bool _ignorePauseEvents; // Set by HandleMainMenu while it unpauses on its own.

    // -- IModalUI --
    public string ModalId => "Pause";
    public ModalCloseKey CloseKey => ModalCloseKey.Escape;   // ESC opens and closes the pause menu.
    public bool BlocksPause   => false;   // It IS the pause menu: it does not block itself.
    public bool PausesGame    => true;
    public void RequestClose() => PauseManager.RequestUnpause();

    private void Awake()
    {
        if (view == null)
        {
            Debug.LogError($"[{nameof(PauseManagerUI)}] view not assigned in the Inspector.");
            return;
        }

        view.gameObject.SetActive(false); // Make sure it starts switched off

        if (model == null)
        {
            model = new EmptyScreenModel();
            model.Initialize();
        }

        // A level always begins unpaused. PauseManager lives in the persistent Data scene, so its
        // state outlives this scene: a stray pause latched before gameplay existed (e.g. ESC on
        // the main menu) would otherwise carry in here and freeze the run, and because the state
        // changed before this subscription there is no event left to open the menu on. Clearing it
        // here guarantees a clean start regardless of how it got stuck.
        if (PauseManager.Exists && PauseManager.Instance.IsPaused) PauseManager.RequestUnpause();

        PauseManager.OnPauseStateChanged += HandlePauseStateChanged;

        view.OnContinueClicked += HandleContinue;
        view.OnSettingsClicked += HandleSettings;
        view.OnMainMenuClicked += HandleMainMenu;
        view.OnExitClicked     += HandleExit;
    }

    private void OnDestroy()
    {
        PauseManager.OnPauseStateChanged -= HandlePauseStateChanged;

        if (view == null) return;

        view.OnContinueClicked -= HandleContinue;
        view.OnSettingsClicked -= HandleSettings;
        view.OnMainMenuClicked -= HandleMainMenu;
        view.OnExitClicked     -= HandleExit;
    }
    private void HandlePauseStateChanged(PauseState state)
    {
        if (_ignorePauseEvents) return;

        // Only the latest request is stored. Dropping the ones that arrived during the 0.3 s fade
        // (the old behaviour) let a double ESC leave the menu up while the game was unpaused,
        // still holding UIStateManager's pause, with Continue doing nothing.
        _wantsOpen = state == PauseState.Paused;
        if (_isTransitioning) return;   // The running loop picks it up when its fade ends.

        ApplyRequestedState().Forget();
    }

    protected override void OnBeforeOpen()
    {
        // Time.timeScale and the cursor are governed by UIStateManager.
        if (UIStateManager.Exists) UIStateManager.Instance.Push(this);
    }

    protected override void OnBeforeClose()
    {
        if (UIStateManager.Exists) UIStateManager.Instance.Pop(this);
        view.ResetButtonStates();
    }

    /// <summary>
    /// Opens or closes until the menu matches the latest requested state: a request that lands
    /// mid-fade is applied as soon as that fade ends, and one that cancels out (ESC twice) ends
    /// where it started.
    /// </summary>
    private async UniTaskVoid ApplyRequestedState()
    {
        _isTransitioning = true;
        try
        {
            while (this != null && _wantsOpen != _isOpen)
            {
                if (_wantsOpen)
                {
                    _isOpen = true;
                    UISounds.Play(UISounds.PauseOpen);
                    await Open();
                }
                else
                {
                    _isOpen = false;
                    UISounds.Play(UISounds.PauseClose);
                    await Close();
                }
            }
        }
        finally
        {
            _isTransitioning = false;
        }
    }

    // ── Reaction to the UI buttons ───────────────────────────

    private void HandleContinue()
    {
        // "Continue" only unpauses. If there was a modal open underneath (e.g. SequencePanel),
        // the player goes back to that modal — we do NOT close it. To get cleanly back to
        // gameplay they have to close the modal manually or use "Main Menu".
        PauseManager.RequestUnpause();
    }

    private void HandleSettings()
    {
        if (SettingsController.Instance == null)
        {
            Debug.LogError("[PauseManagerUI] SettingsController.Instance is null. " +
                           "Is the UI_Settings scene loaded in the bootstrap?");
            return;
        }
        SettingsController.Instance.OpenScreen();
    }

    /// <summary>Quits the game, the same way the main menu's Exit does.</summary>
    private void HandleExit() => ScreenManager.RequestQuit();

    private void HandleMainMenu()
    {
        // The flag stops HandlePauseStateChanged: the RequestUnpause calls below would fire a
        // close that competes with CloseAll(). It is released at the end of the method,
        // once those events have already gone through — leaving it true hung the pause forever.
        _ignorePauseEvents = true;

        // Close any leftover modal (sequence panel, etc.) before exiting.
        if (UIStateManager.Exists) UIStateManager.Instance.CloseAll();
        Time.timeScale = 1f;

        PauseManager.RequestUnpause();

        if (screenChannel != null)
            screenChannel.RaisePushScreen("Menu");
        else
            Debug.LogError("[PauseManagerUI] The ScreenEventChannel is not assigned.");

        _ignorePauseEvents = false;
    }

}
