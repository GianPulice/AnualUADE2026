using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// Play-mode smoke test of the real boot. An edit-mode [UnityTest] that enters Play itself
/// (<see cref="EnterPlayMode"/>), because the game code has no asmdef a PlayMode test assembly
/// could reference. Entering Play always starts at Bootstrap (PlayModeStartSceneSetter), so this
/// boots the actual game up to the main menu.
///
/// Read-only on the player's data: it creates no run, writes no save slot and changes no setting.
/// The module check puts the manager back with a session reset before leaving.
///
/// Everything happens in ONE Play session: with domain reload on, each enter/exit costs a reload.
/// The test framework fails the test on any unhandled Debug.LogError during the boot — that is
/// part of what it checks.
/// </summary>
public class BootPlayModeTests
{
    private const float BootTimeoutSeconds = 90f;

    [UnityTest]
    public IEnumerator Boot_ReachesTheMainMenu_WithItsManagers()
    {
        // Must be the first statement: after the domain reload the enumerator resumes past it, and
        // anything computed before it would be lost.
        yield return new EnterPlayMode();

        // The editor is usually not focused while tests run; without this, Play does not advance.
        Application.runInBackground = true;

        float deadline = Time.realtimeSinceStartup + BootTimeoutSeconds;
        while (!IsLoaded("MainMenu") && Time.realtimeSinceStartup < deadline)
            yield return null;

        try
        {
            Assert.IsTrue(IsLoaded("Data"), "The Data scene (persistent managers) did not load.");
            Assert.IsTrue(IsLoaded("MainMenu"), $"The main menu did not load within {BootTimeoutSeconds} s.");

            Assert.IsTrue(ModuleManager.Exists, "ModuleManager missing");
            Assert.IsTrue(PuzzleStateManager.Exists, "PuzzleStateManager missing");
            Assert.IsTrue(InventoryManager.Exists, "InventoryManager missing");
            Assert.IsTrue(PauseManager.Exists, "PauseManager missing");
            Assert.IsTrue(UIStateManager.Exists, "UIStateManager missing");
            Assert.IsTrue(AudioManager.Exists, "AudioManager missing");

            Assert.IsFalse(PauseManager.Instance.IsPaused, "The menu must not start paused.");

            CheckResolutionList();
            CheckModuleRestore();
        }
        finally
        {
            if (ModuleManager.Exists) ModuleManager.Instance.ResetForNewSession();
        }

        // Let a few frames run after the checks, so an error they trigger late still fails the test.
        for (int i = 0; i < 10; i++) yield return null;

        yield return new ExitPlayMode();
    }

    private static bool IsLoaded(string sceneName) => SceneManager.GetSceneByName(sceneName).isLoaded;

    /// <summary>The Options resolution list, built from the monitor (fix of 25/12/2026).</summary>
    private static void CheckResolutionList()
    {
        var sizes = ScreenSettingsApplier.AvailableResolutions;
        Assert.IsNotEmpty(sizes, "The resolution dropdown would be empty.");

        int native = ScreenSettingsApplier.NativeResolutionIndex;
        Assert.That(native, Is.InRange(0, sizes.Count - 1), "The native size is not in the list.");

        for (int i = 1; i < sizes.Count; i++)
        {
            // Widest first, then tallest — the order of Windows' own display settings, not by area.
            bool ordered = sizes[i - 1].x > sizes[i].x || (sizes[i - 1].x == sizes[i].x && sizes[i - 1].y > sizes[i].y);
            Assert.IsTrue(ordered, $"Not widest-first at {i}: {sizes[i - 1]} before {sizes[i]}.");
        }

        int saved = ScreenSettingsApplier.GetSavedResolutionIndex();
        Assert.That(saved, Is.InRange(0, sizes.Count - 1), "The saved resolution reads outside the list.");
    }

    /// <summary>A save restores a running module with its time left (fix of 25/12/2026).</summary>
    private static void CheckModuleRestore()
    {
        ModuleManager modules = ModuleManager.Instance;
        modules.ResetForNewSession();
        Assert.IsNull(modules.GetActiveModule(), "A fresh session has no active module.");

        ModuleRuntime first = modules.GetRuntime("M1_Legs");
        Assert.IsNotNull(first, "ModuleManager has no modules configured.");

        modules.RestoreActiveModule(first.ModuleID, 42f);
        Assert.AreSame(first, modules.GetActiveModule());
        Assert.AreEqual(ModuleStatus.Active, first.Status);
        Assert.AreEqual(42f, first.TimeRemaining, 0.001f);
        Assert.IsTrue(first.HasBeenActivated, "Its start zone must see it as already activated.");

        modules.ResetForNewSession();
        modules.RestoreActiveModule(first.ModuleID, 1_000_000f);
        Assert.AreEqual(first.Data.TimerDuration, modules.GetRuntime(first.ModuleID).TimeRemaining, 0.001f,
            "A saved time longer than the module's duration is capped.");

        modules.RestoreActiveModule("no_such_module", 10f); // ignored, must not throw
    }
}
