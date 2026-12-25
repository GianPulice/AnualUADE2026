using System;
using System.Collections.Generic;
using UnityEngine;

public class PuzzleStateManager : Singleton<PuzzleStateManager>, ISessionResettable
{
    private readonly HashSet<string> completedPuzzles = new HashSet<string>();
    private readonly HashSet<string> insertedSockets = new HashSet<string>();
    private readonly HashSet<string> openedDoors = new HashSet<string>();
    private readonly Dictionary<string, int> valvePositions = new Dictionary<string, int>();
    private readonly Dictionary<string, string> containerSlots = new Dictionary<string, string>();

    /// <summary>
    /// A puzzle was completed for the first time. Raised once per id — re-completing an already
    /// completed puzzle is silent, and <see cref="RestoreSnapshot"/> never raises it.
    ///
    /// Static so that <see cref="Checkpoint"/> can subscribe from its own OnEnable without
    /// depending on this singleton's GameObject having woken up first.
    /// </summary>
    public static event Action<string> OnPuzzleCompleted;

    /// <summary>
    /// The puzzle progress was just overwritten in one go: <see cref="RestoreSnapshot"/> (a loaded
    /// save) or <see cref="RestoreCheckpointSnapshot"/> (a capture's rollback). Raised at the end of
    /// both, with the collections already in their new state. Whatever shows that state without
    /// asking for it every frame re-reads it here — the sockets' inserted look
    /// (<see cref="SocketInteractable"/>) — since neither restore raises
    /// <see cref="OnPuzzleCompleted"/> or any per-item event.
    /// </summary>
    public static event Action OnProgressRestored;

    /// <summary>
    /// Static event state survives leaving Play mode when domain reload is disabled, which would
    /// leave listeners from the previous run hooked to destroyed objects.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        OnPuzzleCompleted = null;
        OnProgressRestored = null;
    }

    void Awake()
    {
        CreateSingleton(true);
        GameSession.Register(this);
    }

    void OnDestroy()
    {
        GameSession.Unregister(this);
    }

    /// <summary>
    /// <see cref="ISessionResettable"/> — dispatched by <see cref="GameSession.BeginNewSession"/>.
    /// Clears every collection so the next run starts with no puzzles completed, no sockets
    /// inserted, no doors opened, and every valve / container back at its default.
    /// </summary>
    public void ResetForNewSession()
    {
        completedPuzzles.Clear();
        insertedSockets.Clear();
        openedDoors.Clear();
        valvePositions.Clear();
        containerSlots.Clear();
    }


    public void SetPuzzleCompleted(string puzzleId)
    {
        if (string.IsNullOrWhiteSpace(puzzleId)) return;

        // HashSet.Add returns false when the id was already there: only the first completion
        // is an event, so a checkpoint does not re-activate every time the puzzle is re-run.
        if (!completedPuzzles.Add(puzzleId)) return;

        // Taken before the event so a presenter (a reward box) is holding the puzzle by the time
        // anyone hears about it; settled right after it when nobody holds it.
        bool held = PuzzleCompletionAftermath.BeginHold(puzzleId);

        OnPuzzleCompleted?.Invoke(puzzleId);

        if (!held) PuzzleCompletionAftermath.SettleNow(puzzleId);
    }

    public bool IsPuzzleCompleted(string puzzleId)
    {
        return !string.IsNullOrWhiteSpace(puzzleId) && completedPuzzles.Contains(puzzleId);
    }

    /// <summary>
    /// Takes the "completed" mark off a puzzle so it can be solved again. Silent, like
    /// <see cref="RestoreSnapshot"/>: a restart is a rollback, not progress. Only for
    /// <see cref="PuzzleCaptureRestart"/>.
    /// </summary>
    public void ClearPuzzleCompleted(string puzzleId)
    {
        if (string.IsNullOrWhiteSpace(puzzleId)) return;
        completedPuzzles.Remove(puzzleId);
    }

    /// <summary>
    /// How many puzzles are completed right now. The story's progress as a number, for the
    /// Nemesis's escalation (plan Fase 7): read this rather than tallying OnPuzzleCompleted,
    /// because RestoreSnapshot refills the set without raising the event.
    /// </summary>
    public int CompletedPuzzleCount => completedPuzzles.Count;

    public void SetSocketInserted(string socketId)
    {
        if (string.IsNullOrWhiteSpace(socketId)) return;
        insertedSockets.Add(socketId);
    }

    public bool IsSocketInserted(string socketId)
    {
        return !string.IsNullOrWhiteSpace(socketId) && insertedSockets.Contains(socketId);
    }

    public void SetDoorOpened(string doorId)
    {
        if (string.IsNullOrWhiteSpace(doorId)) return;
        openedDoors.Add(doorId);
    }

    public bool IsDoorOpened(string doorId)
    {
        return !string.IsNullOrWhiteSpace(doorId) && openedDoors.Contains(doorId);
    }

    public void SetValvePosition(string valveId, int position)
    {
        if (string.IsNullOrWhiteSpace(valveId)) return;
        valvePositions[valveId] = position;
    }

    public int GetValvePosition(string valveId, int defaultValue = 0)
    {
        if (string.IsNullOrWhiteSpace(valveId)) return defaultValue;
        return valvePositions.TryGetValue(valveId, out int position) ? position : defaultValue;
    }

    public void SetContainerSlot(string containerId, string slotId)
    {
        if (string.IsNullOrWhiteSpace(containerId)) return;
        if (string.IsNullOrWhiteSpace(slotId)) return;

        containerSlots[containerId] = slotId;
    }

    public string GetContainerSlot(string containerId, string defaultSlotId = "")
    {
        if (string.IsNullOrWhiteSpace(containerId)) return defaultSlotId;

        return containerSlots.TryGetValue(containerId, out string slotId)
            ? slotId
            : defaultSlotId;
    }

    public void ClearContainerSlot(string containerId)
    {
        if (string.IsNullOrWhiteSpace(containerId)) return;

        if (containerSlots.ContainsKey(containerId))
            containerSlots.Remove(containerId);
    }

    // ── Snapshot / restore (checkpoints) ────────────────────────────────────

    /// <summary>Deep copy of the whole puzzle progress right now.</summary>
    public PuzzleSnapshot Snapshot() =>
        new PuzzleSnapshot(completedPuzzles, insertedSockets, openedDoors, valvePositions, containerSlots);

    /// <summary>
    /// Puts the puzzle progress exactly as a snapshot has it, sockets included. The path of a
    /// loaded save (<see cref="SaveGame"/>), where the inventory comes from the same save and so
    /// agrees with the sockets. A capture's rollback goes through
    /// <see cref="RestoreCheckpointSnapshot"/> instead, which never empties a socket.
    ///
    /// The collections are cleared and refilled rather than reassigned because they are
    /// readonly, and deliberately so: other systems may already hold no reference to them, but
    /// keeping the same instances rules out a stale-reference class of bug entirely.
    ///
    /// Does not raise <see cref="OnPuzzleCompleted"/> — a restore is a rollback, not progress.
    /// Raises <see cref="OnProgressRestored"/> at the end.
    /// </summary>
    public void RestoreSnapshot(PuzzleSnapshot snapshot)
    {
        if (snapshot == null) return;

        completedPuzzles.Clear();
        completedPuzzles.UnionWith(snapshot.CompletedPuzzles);

        insertedSockets.Clear();
        insertedSockets.UnionWith(snapshot.InsertedSockets);

        RestoreDoorsValvesAndSlots(snapshot);
        OnProgressRestored?.Invoke();
    }

    /// <summary>
    /// The capture's rollback (<see cref="CheckpointManager"/>): everything back to the snapshot the
    /// active checkpoint took, EXCEPT what an inserted socket has made final.
    ///
    /// WHY sockets never roll back (decision 25/12/2026): every hub and Zona 2 socket consumes its
    /// item on insert (<c>SO_SocketData.ConsumeItem</c>), and a capture does not give the item back.
    /// Rolled back, the socket was empty again with the item gone for good — the piece could never
    /// be put in again, <c>puzzle_central_piso1</c> never completed and the escape never started.
    /// So an inserted socket stays inserted through a restore: the item is in the machine. The
    /// snapshot's own sockets are added too (a union), so nothing it had is lost either.
    ///
    /// And so does a hub puzzle (<see cref="HubPuzzleController"/>) that is completed: its completion
    /// is nothing but "all its sockets are in", which still holds after this restore. Rolled back, a
    /// hub with every socket full would read as unsolved, and nothing would complete it again
    /// (completion is only checked on an insert, and there is none left to do). Kept silently, like
    /// the rest of the restore: its <see cref="OnPuzzleCompleted"/> already fired once and must not
    /// fire again (the escape starts on it). A hub that is NOT complete but has all its sockets in
    /// (one that was inactive at its last insert) completes through the socket's own re-check after
    /// <see cref="OnProgressRestored"/> (<see cref="SocketInteractable"/>), as a genuine first
    /// completion.
    ///
    /// Everything else (doors, valves, container slots, every other completed puzzle) rolls back
    /// exactly as before.
    /// </summary>
    public void RestoreCheckpointSnapshot(PuzzleSnapshot snapshot)
    {
        if (snapshot == null) return;

        // The hubs completed right now, read before the set is overwritten. Inactive ones too: a hub
        // whose part of the level is switched off is still solved.
        List<string> keptHubs = null;
        foreach (HubPuzzleController hub in FindObjectsByType<HubPuzzleController>(FindObjectsInactive.Include))
        {
            if (hub == null || !IsPuzzleCompleted(hub.PuzzleId)) continue;
            (keptHubs ??= new List<string>()).Add(hub.PuzzleId);
        }

        completedPuzzles.Clear();
        completedPuzzles.UnionWith(snapshot.CompletedPuzzles);
        if (keptHubs != null) completedPuzzles.UnionWith(keptHubs);

        // A union, never a clear: see above.
        insertedSockets.UnionWith(snapshot.InsertedSockets);

        RestoreDoorsValvesAndSlots(snapshot);
        OnProgressRestored?.Invoke();
    }

    /// <summary>The part both restores share: doors, valves and container slots, exactly as the
    /// snapshot has them.</summary>
    private void RestoreDoorsValvesAndSlots(PuzzleSnapshot snapshot)
    {
        openedDoors.Clear();
        openedDoors.UnionWith(snapshot.OpenedDoors);

        valvePositions.Clear();
        foreach (KeyValuePair<string, int> pair in snapshot.ValvePositions)
            valvePositions[pair.Key] = pair.Value;

        containerSlots.Clear();
        foreach (KeyValuePair<string, string> pair in snapshot.ContainerSlots)
            containerSlots[pair.Key] = pair.Value;
    }
}

/// <summary>
/// Copy of the five puzzle-progress collections at one point in time.
///
/// Taken when a <see cref="Checkpoint"/> activates and restored when the Nemesis catches the
/// player, so a capture rolls back to the last safe state instead of ending the run.
///
/// The collections are copied, never referenced: the live ones keep mutating after the snapshot
/// is taken, so holding references would make the snapshot track the present.
/// </summary>
public sealed class PuzzleSnapshot
{
    internal readonly HashSet<string> CompletedPuzzles;
    internal readonly HashSet<string> InsertedSockets;
    internal readonly HashSet<string> OpenedDoors;
    internal readonly Dictionary<string, int> ValvePositions;
    internal readonly Dictionary<string, string> ContainerSlots;

    internal PuzzleSnapshot(
        HashSet<string> completedPuzzles,
        HashSet<string> insertedSockets,
        HashSet<string> openedDoors,
        Dictionary<string, int> valvePositions,
        Dictionary<string, string> containerSlots)
    {
        CompletedPuzzles = new HashSet<string>(completedPuzzles);
        InsertedSockets  = new HashSet<string>(insertedSockets);
        OpenedDoors      = new HashSet<string>(openedDoors);
        ValvePositions   = new Dictionary<string, int>(valvePositions);
        ContainerSlots   = new Dictionary<string, string>(containerSlots);
    }
}
