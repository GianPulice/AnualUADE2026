using System;
using UnityEngine;

public static class GameResultManager
{
    /// <summary>
    /// Wire the static reset into <see cref="GameSession.BeginNewSession"/> so a New Game / Retry
    /// clears the reported flag alongside every instance manager. Runs on each Play so the hook
    /// survives domain-reload-disabled enters into Play mode.
    ///
    /// AfterAssembliesLoaded, NOT SubsystemRegistration: GameSession clears OnNewSessionStarting in
    /// SubsystemRegistration, and Unity does not order methods of the same load type. When the clear
    /// ran second the hook was wiped, the reported flag never reset, and every run after the first
    /// result ignored its WinTrigger (WIR-035).
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
    private static void HookSessionReset()
    {
        GameSession.OnNewSessionStarting -= ResetSession;
        GameSession.OnNewSessionStarting += ResetSession;
    }

    /// <summary>
    /// Static state survives leaving Play mode when domain reload is disabled: a result reported in
    /// the last Play would block the next one, and the events would keep destroyed subscribers.
    /// SubsystemRegistration runs before AfterAssembliesLoaded, so the hooks static classes add
    /// there (<see cref="SaveGame"/> on OnRunLost / OnRunWon, <see cref="HookSessionReset"/>) are
    /// added again after this clear. The presenters register from their scene's OnEnable.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        OnGameResult = null;
        OnRunLost = null;
        OnRunWon = null;
        OnResultCleared = null;
        WinPresenter = null;
        GameOverPresenter = null;
        ResetSession(); // _resultReported, RetryInPlace, the model.
    }

    ///<summary>
    ///Fired when the game ends or wins. ResultScreenController (Lose/GameOver) and WinController
    ///subscribe to this event and each one filters by the GameState it handles.
    ///</summary>

    //--Event ----------------------
    public static event Action<GameResultModel> OnGameResult;

    // -- Internal Model -----------
    private static GameResultModel _model;
    private static bool            _resultReported;

    static GameResultManager()
    {
        _model = new GameResultModel();
        _model.Initialize();
    }

    /// <summary>
    /// Optional win presentation (the escape's last shot, the gate slamming shut). When set,
    /// ReportWin lets it play first and only raises the result when it calls back. Null =
    /// immediate, as before. Same contract as <see cref="GameOverPresenter"/>.
    /// </summary>
    public static IWinPresenter WinPresenter { get; set; }

    public static void ReportWin(float time, int completedModules)
    {
        if (_resultReported) return;

        // Flagged before the presentation, as ReportGameOver does: a module running out while the
        // shot plays must not end the run a second time.
        _resultReported = true;

        RaiseRunWon();

        if (WinPresenter != null)
        {
            WinPresenter.PresentWin(() => CommitWin(time, completedModules));
            return;
        }

        CommitWin(time, completedModules);
    }

    private static void CommitWin(float time, int completedModules)
    {
        _model.SetResult(GameState.Win, time, completedModules);
        OnGameResult?.Invoke(_model);
    }

    public static void ReportLoss(float time, int completedModules)
    {
        if (_resultReported) return;
        _resultReported = true;

        RaiseRunLost();

        _model.SetResult(GameState.Lose, time, completedModules);
        OnGameResult?.Invoke(_model);
    }

    /// <summary>
    /// The run is lost (Lose or GameOver). Raised the moment the loss is reported, BEFORE any defeat
    /// cinematic, so <see cref="SaveGame"/> deletes the run's save even if the game is closed while
    /// the cinematic plays. Not raised for a win.
    /// </summary>
    public static event Action OnRunLost;

    // A listener throwing must not stop the result screen from showing.
    private static void RaiseRunLost()
    {
        try
        {
            OnRunLost?.Invoke();
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }
    }

    /// <summary>
    /// The run is won. Raised the moment the win is reported, BEFORE the win presentation (the
    /// gate shot), so <see cref="SaveGame"/> marks the slot resolved even if the game is closed while
    /// it plays. The mirror of <see cref="OnRunLost"/>.
    /// </summary>
    public static event Action OnRunWon;

    private static void RaiseRunWon()
    {
        try
        {
            OnRunWon?.Invoke();
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }
    }

    /// <summary>
    /// Optional defeat presentation (the explosion cinematic). When set, ReportGameOver lets it
    /// play first and only raises the result when it calls back. Null = immediate, as before.
    /// </summary>
    public static IGameOverPresenter GameOverPresenter { get; set; }

    /// <param name="cause">
    /// The module whose explosion ended the run, so the presenter knows what to frame. Null when
    /// the defeat does not come from a single module.
    /// </param>
    /// <param name="result">
    /// The screen the run ends on: a Lose offers a Retry, a GameOver does not. Both are a loss:
    /// <see cref="OnRunLost"/> is raised for either, and <see cref="SaveGame"/> deletes the run's save
    /// (a Retry starts the first level again, in the same slot).
    /// </param>
    public static void ReportGameOver(float time, int resolvedModules, ModuleRuntime cause = null,
                                      GameState result = GameState.GameOver)
    {
        if (_resultReported) return;

        // Flagged BEFORE the presentation, not after: while the cinematic plays, a capture or the
        // all-exploded path could report again and the run would end twice.
        _resultReported = true;

        if (result == GameState.Lose || result == GameState.GameOver) RaiseRunLost();

        if (GameOverPresenter != null)
        {
            GameOverPresenter.PresentGameOver(cause, () => CommitGameOver(time, resolvedModules, result));
            return;
        }

        CommitGameOver(time, resolvedModules, result);
    }

    private static void CommitGameOver(float time, int resolvedModules, GameState result)
    {
        _model.SetResult(result, time, resolvedModules);
        OnGameResult?.Invoke(_model);
    }

    /// <summary>
    /// Whether the explosion that was just raised ends the run, per the SO_GameOverRules on
    /// ModuleManager (which reports the GameOver itself). Valid inside an
    /// <see cref="ModuleEvents.OnExploded"/> handler: ModuleManager marks the module Exploded
    /// before raising the event, so the count already includes it.
    /// </summary>
    public static bool ExplosionEndsRun(ModuleRuntime exploded) =>
        ModuleManager.Exists && ModuleManager.Instance.ExplosionEndsRun(exploded);

    /// <summary>
    /// A defeat the level can take back without reloading: Retry asks it first, and when it says yes
    /// (returns true) the level picks up where it decides and nothing is reloaded. The escape sets
    /// it when the Nemesis catches the player, to replay the cinematic from the eyes on. Null, or a
    /// false, = the usual Retry (a whole new session).
    /// </summary>
    public static Func<bool> RetryInPlace { get; set; }

    /// <summary>The result was taken back (<see cref="TryRetryInPlace"/>): what went quiet or stopped
    /// for the result screen can start again.</summary>
    public static event Action OnResultCleared;

    public static bool TryRetryInPlace()
    {
        Func<bool> handler = RetryInPlace;
        if (handler == null) return false;

        RetryInPlace = null;
        if (!handler()) return false;

        // Reported again is allowed: the run goes on.
        ResetSession();
        OnResultCleared?.Invoke();
        return true;
    }

    /// <summary>Call when loading the gameplay scene to allow a new result to be reported.</summary>
    public static void ResetSession()
    {
        // GameOverPresenter is NOT cleared here: the presenter lives in the scene and registers
        // and unregisters itself in OnEnable/OnDisable.
        _resultReported = false;
        RetryInPlace = null;
        _model = new GameResultModel();
        _model.Initialize();
    }

}
