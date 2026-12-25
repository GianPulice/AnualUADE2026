using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Owns the state of the device modules for a run.
///
/// Responsibilities:
///  • Build one <see cref="ModuleRuntime"/> per <see cref="ModuleData"/> in the config.
///  • Enforce sequentiality (only one module Active at a time) and the prerequisite chain
///    (module N cannot activate until N-1 is Resolved).
///  • Tick the active module's timer with unscaledDeltaTime, so it keeps counting while the
///    inventory pauses the game.
///  • Detect explosion, raise <see cref="ModuleEvents.OnExploded"/>, apply penalty via the
///    player, and report game over via <see cref="GameResultManager"/> when the explosion ends
///    the run (see <see cref="SO_GameOverRules"/>).
///
/// Lives as a Singleton (DontDestroyOnLoad) hosted in the Data scene alongside InventoryManager
/// and PuzzleStateManager. Designers control everything through <see cref="SO_ModulesConfig"/> —
/// no inspector or code edits are needed to add/reorder modules or tweak timers.
/// </summary>
public class ModuleManager : Singleton<ModuleManager>, ISessionResettable
{
    [Header("Config")]
    [Tooltip("Ordered list of modules for this run. Designers edit this asset — the manager only reads it.")]
    [SerializeField] private SO_ModulesConfig config;

    [Tooltip("Which explosion ends the run. Empty = GameOver only when every module has exploded.")]
    [SerializeField] private SO_GameOverRules gameOverRules;

    [Header("Debug")]
    [Tooltip("Verbose logging for the module lifecycle. Turn off in shipping builds.")]
    [SerializeField] private bool debugLog = true;

    [Tooltip("Editor and development builds only: explodes a module right away, to test the explosion " +
             "sequence without waiting out a timer. Takes the active module; with none active, forces " +
             "the next module that was never activated. None = off.")]
    [SerializeField] private KeyCode debugExplodeKey = KeyCode.F8;

    private readonly List<ModuleRuntime> runtimes = new List<ModuleRuntime>();
    private ModuleRuntime activeRuntime;
    private float sessionTime;
    private bool gameOverReported;
    private int pauseRequestCount;

    // ── Unity ────────────────────────────────────────────────────────────────────

    private void Awake()
    {
        CreateSingleton(true);
        BuildRuntimes();
        PuzzleStateManager.OnPuzzleCompleted += HandlePuzzleCompleted;
        PuzzleCompletionAftermath.Settled += HandlePuzzleSettled;
        PauseManager.OnPauseStateChanged += HandlePauseStateChanged;
        GameSession.Register(this);
    }

    private void OnDestroy()
    {
        PuzzleStateManager.OnPuzzleCompleted -= HandlePuzzleCompleted;
        PuzzleCompletionAftermath.Settled -= HandlePuzzleSettled;
        PauseManager.OnPauseStateChanged -= HandlePauseStateChanged;
        GameSession.Unregister(this);
    }

    /// <summary>Pause the timer while the pause menu is open — spec §7: the timer must not tick
    /// while the player has no control over the character.</summary>
    private void HandlePauseStateChanged(PauseState state)
    {
        if (state == PauseState.Paused) PauseTicking();
        else ResumeTicking();
    }

    /// <summary>Resolve the module that declares this puzzle as its associated puzzle, if any.</summary>
    private void HandlePuzzleCompleted(string puzzleId)
    {
        if (string.IsNullOrEmpty(puzzleId)) return;

        foreach (ModuleRuntime r in runtimes)
        {
            if (r.Data != null && r.Data.AssociatedPuzzleId == puzzleId)
            {
                ResolveModule(r.ModuleID);
                return;
            }
        }
    }

    /// <summary>
    /// Start the module this puzzle starts (<see cref="ModuleData.IsStartedBy"/>): the first of its
    /// puzzles to be solved starts the timer, so the first sub-puzzle is played off the clock. On
    /// Settled, not OnPuzzleCompleted: with a reward box, its cinematic plays first, and the
    /// timer's count-up on the camera feed would run under it. The other start puzzles, solved
    /// later, find the module already activated and are ignored.
    /// </summary>
    private void HandlePuzzleSettled(string puzzleId)
    {
        for (int i = 0; i < runtimes.Count; i++)
        {
            if (runtimes[i].Data == null || !runtimes[i].Data.IsStartedBy(puzzleId)) continue;
            if (runtimes[i].HasBeenActivated) return;

            Log($"'{puzzleId}' solved: it starts '{runtimes[i].ModuleID}'.");
            ActivateModule(i);
            return;
        }
    }

    /// <summary>
    /// The run's first module waits for the puzzle that starts it. The run is already under way:
    /// that first sub-puzzle is off the module's clock, not off the session's.
    /// </summary>
    private bool FirstModuleWaitsOnPuzzle =>
        runtimes.Count > 0 && runtimes[0].Data != null && runtimes[0].Data.StartsOnPuzzle;

    private void Update()
    {
        // The run's clocks only move while there is a run on screen: with no player in the world
        // (back in the main menu, between levels behind the loading screen) the active module
        // waits instead of running out — and exploding, or ending the run — in the menu.
        if (!PlayerRegistry.HasPlayer) return;

        // Session time starts ticking as soon as the first module goes Active, or right away when it
        // waits on a puzzle to start. Before that we are still in menus / bootstrapping and should
        // not count. Never while the pause menu is open: unscaled time goes on there, and the
        // result screen would count the minutes spent in it. Only the pause menu, not every
        // PauseTicking: a cinematic or a document read stops the module's countdown, but it is
        // still time played.
        bool pauseMenuOpen = PauseManager.Exists && PauseManager.Instance.IsPaused;
        if (!pauseMenuOpen &&
            (activeRuntime != null || GetResolvedCount() > 0 || GetExplodedCount() > 0 || FirstModuleWaitsOnPuzzle))
            sessionTime += Time.unscaledDeltaTime;

        // Editor and Development Build, like every other debug key.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (debugExplodeKey != KeyCode.None && Input.GetKeyDown(debugExplodeKey)) DebugExplodeNow();
#endif

        TickActive();
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    /// <summary>
    /// Goes through the same Explode a timer reaching zero uses, so every listener (penalty,
    /// explosion sequence, Architect, game over on the last one) reacts as in a real run. With no
    /// module active, the next never-activated one is forced active first, skipping the
    /// prerequisite chain: testing the second module should not mean solving the first.
    /// </summary>
    [ContextMenu("Debug: Explode Module Now")]
    private void DebugExplodeNow()
    {
        if (activeRuntime == null)
        {
            ModuleRuntime next = runtimes.Find(r => !r.HasBeenActivated);
            if (next == null)
            {
                Debug.LogWarning("[ModuleManager] Debug explode: no module left to explode.");
                return;
            }

            next.HasBeenActivated = true;
            next.Status = ModuleStatus.Active;
            next.IsTimerRunning = true;
            activeRuntime = next;
            ModuleEvents.RaiseStateChanged(next);
        }

        Log($"Debug explode: '{activeRuntime.ModuleID}'.");
        Explode(activeRuntime);
    }
#endif

    // ── Public API — called by triggers, puzzles, skill-checks, player ──────────────────

    /// <summary>
    /// Activate a module by its index in the config. Called by <see cref="ZoneTrigger"/> the first
    /// time the player enters the zone, or by the first of the module's start puzzles to be solved
    /// (<see cref="HandlePuzzleSettled"/>). Silently ignored if the module is already activated, the
    /// index is out of range, or the previous module has not been resolved yet.
    /// </summary>
    public void ActivateModule(int index)
    {
        if (index < 0 || index >= runtimes.Count)
        {
            Log($"ActivateModule({index}) ignored: index out of range (count={runtimes.Count}).");
            return;
        }

        ModuleRuntime target = runtimes[index];

        if (target.HasBeenActivated)
        {
            Log($"ActivateModule({index}) ignored: '{target.ModuleID}' was already activated.");
            return;
        }

        // The previous module has to be over, whichever way it ended. Exploded counts: when the
        // explosion is not a GameOver the run goes on to the next level, and demanding Resolved
        // there would leave every later module unable to ever start.
        ModuleStatus previous = index > 0 ? runtimes[index - 1].Status : ModuleStatus.Resolved;
        if (previous != ModuleStatus.Resolved && previous != ModuleStatus.Exploded)
        {
            Log($"ActivateModule({index}) blocked: previous module '{runtimes[index - 1].ModuleID}' " +
                $"is '{previous}', must be Resolved or Exploded first.");
            return;
        }

        if (activeRuntime != null)
        {
            // Should not happen with a well-formed config (the previous module must be Resolved,
            // which sets activeRuntime = null). Guard defensively so a malformed setup does not
            // start two timers.
            Log($"ActivateModule({index}) blocked: another module '{activeRuntime.ModuleID}' is still Active.");
            return;
        }

        target.HasBeenActivated = true;
        target.Status = ModuleStatus.Active;
        target.TimeRemaining = target.Data.TimerDuration;
        target.IsTimerRunning = true;
        activeRuntime = target;

        Log($"Module '{target.ModuleID}' activated ({target.Data.TimerDuration:F1}s).");
        ModuleEvents.RaiseStateChanged(target);
    }

    /// <summary>
    /// Convenience overload for ZoneTrigger, which holds a ModuleData reference. A module started
    /// by its puzzles (<see cref="ModuleData.StartsOnPuzzle"/>) ignores the zone: walking in no
    /// longer starts its clock.
    /// </summary>
    public void ActivateModule(ModuleData data)
    {
        if (data == null) return;
        if (data.StartsOnPuzzle)
        {
            Log($"ActivateModule('{data.ModuleID}') from a zone ignored: its puzzles start it.");
            return;
        }
        int index = IndexOf(data);
        if (index >= 0) ActivateModule(index);
    }

    /// <summary>
    /// Marks a module as Resolved. Called by <see cref="PuzzleController.CompletePuzzle"/> when the
    /// associated puzzle finishes. If the module had already exploded it is left Exploded: the
    /// penalty stays and it never counts as resolved.
    /// </summary>
    public void ResolveModule(string moduleId)
    {
        ModuleRuntime target = GetRuntime(moduleId);
        if (target == null)
        {
            Log($"ResolveModule('{moduleId}') ignored: no module with that id.");
            return;
        }

        if (target.Status == ModuleStatus.Resolved)
        {
            Log($"ResolveModule('{moduleId}') ignored: already Resolved.");
            return;
        }

        // Exploded is terminal: finishing the puzzle late still opens its doors (PuzzleStateManager
        // records it), but the module stays failed in the HUD, the win count and the Architect.
        if (target.Status == ModuleStatus.Exploded)
        {
            Log($"ResolveModule('{moduleId}') ignored: already Exploded — stays unresolved.");
            return;
        }

        // Never started: there is no countdown to stop. Marking it Resolved would unlock the next
        // module out of order, and the debug explode (which picks the first never-activated module)
        // would then blow up a module the HUD already shows as resolved.
        if (!target.HasBeenActivated)
        {
            Log($"ResolveModule('{moduleId}') ignored: never activated.");
            return;
        }

        target.IsTimerRunning = false;
        target.Status = ModuleStatus.Resolved;
        if (activeRuntime == target) activeRuntime = null;

        Log($"Module '{moduleId}' resolved on time — no penalty.");

        ModuleEvents.RaiseStateChanged(target);
    }

    /// <summary>
    /// Puts a module straight into a finished state — Resolved or Exploded — as if it had been
    /// played earlier in the run. For a level entered without playing the ones before it
    /// (<see cref="LevelStartState"/>, editor testing) and, later, for a save restore.
    ///
    /// A restore, not progress: no event is raised, no explosion is presented and no GameOver is
    /// checked. The HUD, the LEDs and the camera feed read the manager on their own, and the
    /// player picks the penalties up from <see cref="GetAllModules"/> when it starts.
    /// </summary>
    public void RestoreModuleState(string moduleId, ModuleStatus status)
    {
        ModuleRuntime target = GetRuntime(moduleId);
        if (target == null)
        {
            Log($"RestoreModuleState('{moduleId}') ignored: no module with that id.");
            return;
        }

        if (status != ModuleStatus.Resolved && status != ModuleStatus.Exploded)
        {
            Log($"RestoreModuleState('{moduleId}') ignored: only Resolved or Exploded can be restored.");
            return;
        }

        target.HasBeenActivated = true;
        target.IsTimerRunning = false;
        target.Status = status;
        target.TimeRemaining = status == ModuleStatus.Exploded ? 0f : target.TimeRemaining;
        if (activeRuntime == target) activeRuntime = null;

        Log($"Module '{moduleId}' restored as {status}.");
    }

    /// <summary>
    /// Puts a module back running, with the time it had left, as a save found it
    /// (<see cref="SaveGame"/>). Call after the session reset and after the modules before it were
    /// restored, before the level loads.
    ///
    /// A restore, like <see cref="RestoreModuleState"/>: no event is raised. The timer ticks only
    /// once the player is in the level (<see cref="Update"/>); the HUD, the beeper and the camera feed
    /// read the active module from the manager on their own, the feed with its usual start (the
    /// count-up lands on the time left). Its zone and its start puzzles find it already activated.
    /// Ignored while another module is active: there is only ever one.
    /// </summary>
    public void RestoreActiveModule(string moduleId, float timeRemaining)
    {
        ModuleRuntime target = GetRuntime(moduleId);
        if (target == null || target.Data == null)
        {
            Log($"RestoreActiveModule('{moduleId}') ignored: no module with that id.");
            return;
        }

        if (activeRuntime != null && activeRuntime != target)
        {
            Log($"RestoreActiveModule('{moduleId}') ignored: '{activeRuntime.ModuleID}' is already Active.");
            return;
        }

        target.HasBeenActivated = true;
        target.Status = ModuleStatus.Active;
        // Capped at the module's current duration: the config may have shortened it since the save.
        target.TimeRemaining = Mathf.Clamp(timeRemaining, 0f, target.Data.TimerDuration);
        target.IsTimerRunning = true;
        activeRuntime = target;

        Log($"Module '{moduleId}' restored as Active ({target.TimeRemaining:F1}s left).");
    }

    /// <summary>
    /// Puts the run's play time back where a save left it (<see cref="SaveGame"/>). Call after the
    /// session reset, before the level loads.
    /// </summary>
    public void RestoreSessionTime(float seconds)
    {
        sessionTime = Mathf.Max(0f, seconds);
    }

    /// <summary>
    /// Subtract seconds from the active module's timer. Used by systems like the stabilization checks to
    /// apply a time penalty on failure without touching runtime fields directly.
    /// </summary>
    public void ApplyTimePenalty(float seconds)
    {
        if (activeRuntime == null || !activeRuntime.IsTimerRunning || seconds <= 0f) return;

        float before = activeRuntime.TimeRemaining;
        activeRuntime.TimeRemaining = Mathf.Max(0f, before - seconds);

        float applied = activeRuntime.TimeRemaining - before;
        if (applied < 0f) ModuleEvents.RaiseTimeAdjusted(activeRuntime, applied);
    }

    /// <summary>
    /// Give seconds back to the active module's timer, capped at its full duration. The reward side
    /// of <see cref="ApplyTimePenalty"/>. Ignored with no module
    /// running, so it can never revive an exploded one.
    /// </summary>
    public void ApplyTimeBonus(float seconds)
    {
        if (activeRuntime == null || !activeRuntime.IsTimerRunning || seconds <= 0f) return;

        float before = activeRuntime.TimeRemaining;
        activeRuntime.TimeRemaining = Mathf.Min(activeRuntime.Data.TimerDuration, before + seconds);

        float applied = activeRuntime.TimeRemaining - before;
        if (applied > 0f) ModuleEvents.RaiseTimeAdjusted(activeRuntime, applied);
    }

    /// <summary>
    /// Pause the active module's timer. Reference-counted so multiple concurrent pausers
    /// (e.g. a cinematic + a modal UI) do not interfere: the timer only resumes when every
    /// pauser has released. Safe to call even if no module is active.
    ///
    /// Used by cinematics (spec §7 — timer must not tick during non-interactive events) and
    /// can be reused by any future system that needs to freeze the countdown temporarily.
    /// </summary>
    public void PauseTicking()
    {
        pauseRequestCount++;
    }

    /// <summary>Release one pause request. Ignored if there are no pending pauses.</summary>
    public void ResumeTicking()
    {
        if (pauseRequestCount > 0) pauseRequestCount--;
    }

    public bool IsTickingPaused => pauseRequestCount > 0;

    /// <summary>
    /// Report a loss (Nemesis capture, other death states) with the current session's stats so
    /// the result screen sees the same time and resolved-module count as the timer-driven flow.
    /// </summary>
    public void ReportLoss()
    {
        GameResultManager.ReportLoss(sessionTime, GetResolvedCount());
    }

    /// <summary>
    /// Clears all module state and session time. Call when starting a new game (post GameOver
    /// scene reload) so the same manager instance starts from Inactive again.
    /// </summary>
    public void ResetSession()
    {
        BuildRuntimes();
        activeRuntime = null;
        sessionTime = 0f;
        gameOverReported = false;
        pauseRequestCount = 0;
        Log("Session reset.");
    }

    /// <summary><see cref="ISessionResettable"/> — dispatched by <see cref="GameSession.BeginNewSession"/>.</summary>
    public void ResetForNewSession() => ResetSession();

    // ── Queries ─────────────────────────────────────────────────────────────────

    public ModuleRuntime GetActiveModule() => activeRuntime;
    public ModuleRuntime GetRuntime(string moduleId) => runtimes.Find(r => r.ModuleID == moduleId);
    public IReadOnlyList<ModuleRuntime> GetAllModules() => runtimes;
    public float SessionTime => sessionTime;
    public int TotalModules => runtimes.Count;
    public int GetExplodedCount() => runtimes.FindAll(r => r.Status == ModuleStatus.Exploded).Count;
    public int GetResolvedCount() => runtimes.FindAll(r => r.Status == ModuleStatus.Resolved).Count;

    // ── Internals ──────────────────────────────────────────────────────────────

    private void BuildRuntimes()
    {
        runtimes.Clear();

        if (config == null)
        {
            Debug.LogError("[ModuleManager] No SO_ModulesConfig assigned. The module system will not run.");
            return;
        }

        foreach (ModuleData data in config.Modules)
        {
            if (data == null)
            {
                Debug.LogWarning("[ModuleManager] Null entry in SO_ModulesConfig.modules — skipped.");
                continue;
            }
            runtimes.Add(new ModuleRuntime(data));
        }
    }

    private void TickActive()
    {
        if (activeRuntime == null || !activeRuntime.IsTimerRunning) return;
        if (pauseRequestCount > 0) return;

        activeRuntime.TimeRemaining -= Time.unscaledDeltaTime;

        if (activeRuntime.TimeRemaining <= 0f)
        {
            Explode(activeRuntime);
        }
        else
        {
            ModuleEvents.RaiseTimerTick(activeRuntime);
        }
    }

    private void Explode(ModuleRuntime target)
    {
        target.TimeRemaining = 0f;
        target.IsTimerRunning = false;
        target.Status = ModuleStatus.Exploded;
        activeRuntime = null;

        Log($"Module '{target.ModuleID}' EXPLODED. Applying penalty '{target.Data.Penalty}'.");

        ModuleEvents.RaiseExploded(target);

        // With an explosion cinematic in the scene, it raises this itself once it has played.
        if (!ModuleEvents.PenaltyPresenterActive) ModuleEvents.RaisePenaltyApplied(target);

        ModuleEvents.RaiseStateChanged(target);

        CheckGameOver(target);
    }

    /// <summary>
    /// Whether this explosion ends the run, per <see cref="gameOverRules"/>. Valid from inside an
    /// <see cref="ModuleEvents.OnExploded"/> handler: the module is already marked Exploded.
    /// </summary>
    public bool ExplosionEndsRun(ModuleRuntime exploded)
    {
        if (exploded == null || runtimes.Count == 0) return false;

        int explodedCount = GetExplodedCount();
        if (gameOverRules == null) return explodedCount >= runtimes.Count;
        return gameOverRules.EndsRun(exploded.Data, explodedCount, runtimes.Count,
            data => runtimes.Exists(r => r.Data == data && r.Status == ModuleStatus.Exploded));
    }

    private void CheckGameOver(ModuleRuntime lastExploded)
    {
        if (gameOverReported) return;
        if (!ExplosionEndsRun(lastExploded)) return;

        gameOverReported = true;
        bool allExploded = GetExplodedCount() >= runtimes.Count;
        if (allExploded) ModuleEvents.RaiseAllModulesExploded();
        GameState result = gameOverRules != null ? gameOverRules.ExplosionResult : GameState.GameOver;
        GameResultManager.ReportGameOver(sessionTime, GetResolvedCount(), lastExploded, result);
        Log(allExploded
            ? "All modules exploded — GameOver reported."
            : $"Fatal module '{lastExploded.ModuleID}' exploded — GameOver reported.");
    }

    private int IndexOf(ModuleData data)
    {
        for (int i = 0; i < runtimes.Count; i++)
            if (runtimes[i].Data == data) return i;
        return -1;
    }

    private void Log(string msg)
    {
        if (debugLog) Debug.Log($"[ModuleManager] {msg}");
    }
}
