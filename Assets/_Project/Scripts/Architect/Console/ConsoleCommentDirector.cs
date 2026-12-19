using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Architect writing in his console, on his own: he watches what the player does (items,
/// puzzles, keys, modules, the Nemesis chase, hiding, captures, high falls, areas, standing still,
/// wandering about without solving anything, the clock running out) and now and then writes something for nobody,
/// for the fun of it. The player never drives it: there is no input.
///
/// Picks the text from <see cref="SO_ConsoleCommentBank"/> and paces it with
/// <see cref="ConsoleQueue"/>: a random gap between comments (the bank's range), optional comments
/// that come inside it are skipped, important ones wait. He may write while his voice speaks. Under
/// a modal other than the inventory or the stabilization check nothing comes out (it waits).
/// Publishes <see cref="ConsoleEvents.OnCommentPosted"/>, stamped with <see cref="TaskbarClock.Now"/>.
/// </summary>
public class ConsoleCommentDirector : MonoBehaviour
{
    [SerializeField] private SO_ConsoleCommentBank bank;

    [Tooltip("Modals he keeps writing over: the taskbar stays up over these.")]
    [SerializeField] private string[] writesOverModalIds = { "Inventory", "StabilizationCheck" };

    [Tooltip("Metres per second above which the player counts as moving (Idle, Wandering).")]
    [SerializeField, Min(0f)] private float movingSpeed = 0.3f;

    private ConsoleQueue queue;
    private readonly Dictionary<int, SO_ConsoleCommentBank.Choice> pending = new Dictionary<int, SO_ConsoleCommentBank.Choice>();
    private int nextId;

    private float ambientAt;
    private float stillFor;
    private bool idleFired;
    private float sincePuzzle;
    private bool wanderingFired;
    private bool capturing;
    private readonly HashSet<string> timerLowFired = new HashSet<string>();
    private readonly HashSet<string> startedModules = new HashSet<string>();
    private Vector3 lastPlayerPosition;
    private bool hasPlayerPosition;

    private void Awake()
    {
        float gap = bank != null ? Random.Range(bank.GapSeconds.x, bank.GapSeconds.y) : 30f;
        queue = new ConsoleQueue(gap, 2);

        RollAmbient();

        InventoryEvents.OnItemAdded += HandleItemAdded;
        PuzzleStateManager.OnPuzzleCompleted += HandlePuzzleCompleted;
        ModuleEvents.OnStateChanged += HandleModuleStateChanged;
        ModuleEvents.OnTimerTick += HandleTimerTick;
        NemesisEvents.OnChaseStarted += HandleChaseStarted;
        NemesisEvents.OnChaseEnded += HandleChaseEnded;
        HidingEvents.OnEntered += HandleHidden;
        CaptureFadeView.OnCaptureRevealed += HandleCaptureRevealed;
        PlayerEvents.OnPlayerCaptured += HandlePlayerCaptured;
        PlayerEvents.OnLanded += HandleLanded;
        CameraAreaZone.OnCurrentLabelChanged += HandleAreaChanged;
        GameSession.OnNewSessionStarting += HandleNewSession;
        if (bank != null) bank.ResetMemory();
    }

    private void OnDestroy()
    {
        InventoryEvents.OnItemAdded -= HandleItemAdded;
        PuzzleStateManager.OnPuzzleCompleted -= HandlePuzzleCompleted;
        ModuleEvents.OnStateChanged -= HandleModuleStateChanged;
        ModuleEvents.OnTimerTick -= HandleTimerTick;
        NemesisEvents.OnChaseStarted -= HandleChaseStarted;
        NemesisEvents.OnChaseEnded -= HandleChaseEnded;
        HidingEvents.OnEntered -= HandleHidden;
        CaptureFadeView.OnCaptureRevealed -= HandleCaptureRevealed;
        PlayerEvents.OnPlayerCaptured -= HandlePlayerCaptured;
        PlayerEvents.OnLanded -= HandleLanded;
        CameraAreaZone.OnCurrentLabelChanged -= HandleAreaChanged;
        GameSession.OnNewSessionStarting -= HandleNewSession;
    }

    // -- What he watches -------------------------------------------------------------------------

    // Keys get their own mockery; the general item comment when the bank has none for keys.
    private void HandleItemAdded(SO_InventoryItem item)
    {
        string id = item != null ? item.ItemID : null;
        if (item != null && item.Category == ItemCategory.Key && Offer(ConsoleTrigger.KeyPicked, id)) return;
        Offer(ConsoleTrigger.ItemPicked, id);
    }

    private void HandleLanded(PlayerStateManager player, float dropMeters)
    {
        if (bank != null && dropMeters >= bank.FallCommentMeters) Offer(ConsoleTrigger.HighFall, null);
    }

    private void HandlePuzzleCompleted(string puzzleId)
    {
        sincePuzzle = 0f;
        wanderingFired = false;
        Offer(ConsoleTrigger.PuzzleSolved, puzzleId);
    }

    private void HandleModuleStateChanged(ModuleRuntime module)
    {
        if (module == null) return;
        switch (module.Status)
        {
            case ModuleStatus.Active:
                if (startedModules.Add(module.ModuleID)) Offer(ConsoleTrigger.ModuleStarted, module.ModuleID);
                break;
            case ModuleStatus.Resolved:
                Offer(ConsoleTrigger.ModuleDisarmed, module.ModuleID);
                break;
            case ModuleStatus.Exploded:
                Offer(ConsoleTrigger.ModuleExploded, module.ModuleID);
                break;
        }
    }

    private void HandleTimerTick(ModuleRuntime module)
    {
        if (bank == null || module == null || module.Status != ModuleStatus.Active) return;
        if (module.TimeRemaining > bank.TimerLowSeconds) return;
        if (timerLowFired.Contains(module.ModuleID)) return;
        if (Offer(ConsoleTrigger.TimerLow, module.ModuleID)) timerLowFired.Add(module.ModuleID);
    }

    private void HandleChaseStarted() => Offer(ConsoleTrigger.ChaseStarted, null);
    private void HandleChaseEnded() => Offer(ConsoleTrigger.ChaseEnded, null);
    private void HandleHidden(HidingSpot spot) => Offer(ConsoleTrigger.Hidden, null);
    // From the capture until the screen comes back nothing is written (the popup closed on it).
    private void HandlePlayerCaptured(PlayerStateManager player) => capturing = true;

    private void HandleCaptureRevealed()
    {
        capturing = false;
        Offer(ConsoleTrigger.Captured, null);
    }

    private void HandleAreaChanged(string label)
    {
        if (!string.IsNullOrWhiteSpace(label)) Offer(ConsoleTrigger.AreaEntered, label.Trim());
    }

    private void HandleNewSession()
    {
        queue.Clear();
        pending.Clear();
        timerLowFired.Clear();
        startedModules.Clear();
        sincePuzzle = stillFor = 0f;
        wanderingFired = idleFired = capturing = false;

        RollAmbient();
        if (bank != null) bank.ResetMemory();
    }

    // -- Pacing ----------------------------------------------------------------------------------

    private void Update()
    {
        if (bank == null) return;

        TickPlayer();

        // On his own, now and then. Rolled again whether or not it got through, so it is offered
        // once per wait, never every frame.
        if (Time.time >= ambientAt)
        {
            RollAmbient();
            Offer(ConsoleTrigger.Ambient, null);
        }

        if (IsBlocked()) return;
        if (!queue.TryNext(Time.time, out int id)) return;
        if (!pending.TryGetValue(id, out SO_ConsoleCommentBank.Choice choice)) return;
        pending.Remove(id);

        queue.MarkShown(Time.time);
        queue.MinGapSeconds = Random.Range(bank.GapSeconds.x, bank.GapSeconds.y);

        RollAmbient();
        bank.Commit(choice);
        ConsoleEvents.Post(new ConsoleComment(TaskbarClock.Now, choice.Text));
    }

    /// <summary>
    /// Standing still (Idle) and going round the map without solving anything (Wandering): game
    /// time since the last puzzle, walking or not, so pauses do not count.
    /// </summary>
    private void TickPlayer()
    {
        Transform player = PlayerRegistry.CurrentTransform;
        if (!wanderingFired && Time.deltaTime > 0f)
        {
            sincePuzzle += Time.deltaTime;
            if (sincePuzzle >= bank.WanderingSeconds && Offer(ConsoleTrigger.Wandering, null)) wanderingFired = true;
        }

        if (player == null || Time.deltaTime <= 0f)
        {
            hasPlayerPosition = false;
            return;
        }

        Vector3 position = player.position;
        float speed = hasPlayerPosition ? Vector3.Distance(position, lastPlayerPosition) / Time.deltaTime : 0f;
        lastPlayerPosition = position;
        hasPlayerPosition = true;

        if (speed > movingSpeed)
        {
            stillFor = 0f;
            idleFired = false;
        }
        else
        {
            stillFor += Time.deltaTime;
            if (!idleFired && stillFor >= bank.IdleSeconds && Offer(ConsoleTrigger.Idle, null)) idleFired = true;
        }
    }

    /// <summary>Offers a comment for <paramref name="trigger"/>. False when none came or the queue dropped it.</summary>
    private bool Offer(ConsoleTrigger trigger, string id)
    {
        if (bank == null || !bank.TryPick(trigger, id, out SO_ConsoleCommentBank.Choice choice)) return false;

        int key = nextId++;
        if (!queue.Offer(key, choice.Priority, Time.time, out int evicted)) return false;
        if (evicted >= 0) pending.Remove(evicted);
        pending[key] = choice;
        return true;
    }

    /// <summary>When he next writes something on his own, counted from now.</summary>
    private void RollAmbient()
    {
        float wait = bank != null ? Random.Range(bank.AmbientSeconds.x, bank.AmbientSeconds.y) : 120f;
        ambientAt = Time.time + wait;
    }

    private bool IsBlocked() =>
        capturing ||
        UIStateManager.Exists && UIStateManager.Instance.IsAnyModalOpenExcept(writesOverModalIds);
}
