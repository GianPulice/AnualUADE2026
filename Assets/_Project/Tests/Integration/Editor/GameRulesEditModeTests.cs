using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Edit-mode tests of game classes (Assembly-CSharp), not only the pure WIRED.Utils logic. They live
/// in an Editor folder with no asmdef, so they compile into Assembly-CSharp-Editor, which sees the
/// game code. Components are created on throwaway GameObjects: in edit mode their Awake does not
/// run, so these exercise the rules themselves, not the scene wiring.
/// </summary>
public class GameRulesEditModeTests
{
    private readonly List<GameObject> spawned = new List<GameObject>();

    private T Spawn<T>() where T : Component
    {
        var go = new GameObject("Test_" + typeof(T).Name) { hideFlags = HideFlags.HideAndDontSave };
        spawned.Add(go);
        return go.AddComponent<T>();
    }

    [TearDown]
    public void TearDown()
    {
        foreach (GameObject go in spawned)
            if (go != null) Object.DestroyImmediate(go);
        spawned.Clear();
    }

    // ── Puzzle rollback (the capture's checkpoint restore) ──────────────────

    [Test]
    public void CheckpointRestore_KeepsInsertedSockets_AndRollsTheRestBack()
    {
        var puzzles = Spawn<PuzzleStateManager>();
        puzzles.SetSocketInserted("socket_before");
        puzzles.SetValvePosition("valve", 1);
        PuzzleSnapshot checkpoint = puzzles.Snapshot();

        // Progress after the checkpoint: a socket, a door, a valve turn, a plain puzzle.
        puzzles.SetSocketInserted("socket_after");
        puzzles.SetDoorOpened("door_after");
        puzzles.SetValvePosition("valve", 3);
        puzzles.SetPuzzleCompleted("plain_puzzle_after");

        puzzles.RestoreCheckpointSnapshot(checkpoint);

        Assert.IsTrue(puzzles.IsSocketInserted("socket_before"), "A socket from the snapshot must stay in.");
        Assert.IsTrue(puzzles.IsSocketInserted("socket_after"),
            "A socket inserted after the checkpoint consumed its item: it must never roll back.");
        Assert.IsFalse(puzzles.IsDoorOpened("door_after"), "Doors roll back to the snapshot.");
        Assert.AreEqual(1, puzzles.GetValvePosition("valve"), "Valves roll back to the snapshot.");
        Assert.IsFalse(puzzles.IsPuzzleCompleted("plain_puzzle_after"), "A non-hub puzzle rolls back.");
    }

    [Test]
    public void SaveRestore_IsExact_SocketsIncluded()
    {
        var puzzles = Spawn<PuzzleStateManager>();
        PuzzleSnapshot empty = puzzles.Snapshot();
        puzzles.SetSocketInserted("socket");

        puzzles.RestoreSnapshot(empty);

        Assert.IsFalse(puzzles.IsSocketInserted("socket"),
            "Loading a save restores exactly what the file has: the inventory comes from the same file.");
    }

    [Test]
    public void BothRestores_RaiseProgressRestored()
    {
        var puzzles = Spawn<PuzzleStateManager>();
        int raised = 0;
        void Count() => raised++;
        PuzzleStateManager.OnProgressRestored += Count;
        try
        {
            PuzzleSnapshot snapshot = puzzles.Snapshot();
            puzzles.RestoreSnapshot(snapshot);
            puzzles.RestoreCheckpointSnapshot(snapshot);
        }
        finally
        {
            PuzzleStateManager.OnProgressRestored -= Count;
        }

        Assert.AreEqual(2, raised, "Sockets resync their look from this event after either restore.");
    }

    [Test]
    public void Snapshot_IsACopy_NotALiveView()
    {
        var puzzles = Spawn<PuzzleStateManager>();
        PuzzleSnapshot snapshot = puzzles.Snapshot();
        puzzles.SetDoorOpened("door");

        puzzles.RestoreSnapshot(snapshot);

        Assert.IsFalse(puzzles.IsDoorOpened("door"));
    }

    // ── Player lock with owners ─────────────────────────────────────────────

    [Test]
    public void OwnerLock_SurvivesTheSharedUnlock()
    {
        var player = Spawn<PlayerStateManager>();
        var explosion = new object();

        player.SetLock(explosion, true);
        player.IsDisabled = false; // what the checkpoint respawn does

        Assert.IsTrue(player.IsDisabled, "The respawn must not free a player another system is holding.");
        Assert.IsTrue(player.HoldsLock(explosion));

        player.SetLock(explosion, false);
        Assert.IsFalse(player.IsDisabled);
    }

    [Test]
    public void SharedLock_StillWorksAlone()
    {
        var player = Spawn<PlayerStateManager>();

        player.IsDisabled = true;
        Assert.IsTrue(player.IsDisabled);

        player.IsDisabled = false;
        Assert.IsFalse(player.IsDisabled);
    }

    [Test]
    public void OwnerLock_IsPerOwner_AndIdempotent()
    {
        var player = Spawn<PlayerStateManager>();
        var a = new object();
        var b = new object();

        player.SetLock(a, true);
        player.SetLock(a, true);
        player.SetLock(b, true);
        player.SetLock(a, false);

        Assert.IsTrue(player.IsDisabled, "b still holds its lock.");
        Assert.IsFalse(player.HoldsLock(a));

        player.SetLock(b, false);
        Assert.IsFalse(player.IsDisabled);
    }

    [Test]
    public void SetLock_IgnoresNullOwner()
    {
        var player = Spawn<PlayerStateManager>();

        player.SetLock(null, true);

        Assert.IsFalse(player.IsDisabled);
        Assert.IsFalse(player.HoldsLock(null));
    }

    // ── Save format ─────────────────────────────────────────────────────────

    [Test]
    public void SaveData_RoundTrips_RunSeedAndActiveModuleTime()
    {
        var data = new SaveData { hasRunSeed = true, runSeed = 0, clockSeconds = 3600f };
        data.modules.Add(new SavedModule
        {
            moduleId = "M1",
            status = nameof(ModuleStatus.Active),
            timeRemaining = 123.5f,
            timerDuration = 900f,
        });

        SaveData back = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));

        Assert.IsTrue(back.hasRunSeed, "0 is a valid seed: the flag is what says there is one.");
        Assert.AreEqual(0, back.runSeed);
        Assert.AreEqual(ModuleStatus.Active, back.modules[0].Status);
        Assert.AreEqual(123.5f, back.modules[0].timeRemaining, 0.001f);
        Assert.AreEqual(SaveData.CurrentVersion, back.version);
    }

    [Test]
    public void SaveData_OldFileWithoutSeed_ReadsAsNoSeed()
    {
        SaveData back = JsonUtility.FromJson<SaveData>("{\"version\":1,\"slotIndex\":2}");

        Assert.IsFalse(back.hasRunSeed, "A v1 file draws a fresh seed instead of reusing 0.");
        Assert.IsNotNull(back.modules);
        Assert.AreEqual(1, back.version);
    }

    [Test]
    public void SavedModule_UnknownStatus_ReadsAsInactive()
    {
        var module = new SavedModule { status = "NotAStatus" };

        Assert.AreEqual(ModuleStatus.Inactive, module.Status);
    }

    [Test]
    public void RunSeed_Restore_GivesBackTheSameValue_AndTheSameDraws()
    {
        RunSeed.Restore(424242);
        int first = RunSeed.RandomFor("valves").Next();

        RunSeed.Restore(424242);
        int second = RunSeed.RandomFor("valves").Next();

        Assert.AreEqual(424242, RunSeed.Value);
        Assert.AreEqual(first, second, "A loaded run must draw the same puzzle answers it had.");
    }
}
