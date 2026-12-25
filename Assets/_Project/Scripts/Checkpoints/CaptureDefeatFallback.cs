using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// A capture in a scene with no <see cref="CheckpointManager"/> ends the run instead of freezing it.
///
/// WHY: <see cref="PlayerStateManager.OnCaptured"/> locks the player and the Nemesis's Catch state
/// waits for <see cref="CheckpointManager.OnRespawned"/>. Both are released by the manager's respawn
/// and by nothing else, so with no manager in the scene (a test scene, a level set up without one)
/// the game sat on the grab forever: player locked, Nemesis holding, no screen. Here the capture is
/// reported as a defeat through the same path the manager's own "nowhere to respawn" case uses
/// (<see cref="ModuleManager.ReportLoss"/>, or <see cref="GameResultManager.ReportLoss"/> without a
/// module manager), after the grab has had its time on screen.
///
/// Only when there is NO manager at all. A manager that is present but switched off is somebody's
/// decision — <see cref="EscapeChaseRestart"/> disables it during the escape to report its own
/// defeat — and is left alone. GameResultManager reports once per run, so a second report is a no-op.
///
/// Static, installed at load (the same pattern as <see cref="PuzzleCaptureRestart"/>): nothing to
/// place in a scene.
/// </summary>
public static class CaptureDefeatFallback
{
    // The same gap CheckpointManager.captureCutsceneDelay leaves after the grab's shot by default, so
    // the defeat screen comes when the respawn would have.
    private const float DelayAfterShotSeconds = 1.5f;

    // Unsubscribe first: with domain reload off this runs again on every Play start.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        PlayerEvents.OnPlayerCaptured -= HandlePlayerCaptured;
        PlayerEvents.OnPlayerCaptured += HandlePlayerCaptured;
    }

    private static void HandlePlayerCaptured(PlayerStateManager player)
    {
        if (player == null || CheckpointManager.Exists) return;
        ReportDefeatLater(player, player.GetCancellationTokenOnDestroy()).Forget();
    }

    private static async UniTaskVoid ReportDefeatLater(PlayerStateManager player, CancellationToken token)
    {
        bool cancelled = await UniTask.Delay(TimeSpan.FromSeconds(DelayAfterShotSeconds + PlayerEvents.CaptureShotSeconds),
                                             DelayType.UnscaledDeltaTime, cancellationToken: token)
                                      .SuppressCancellationThrow();
        if (cancelled) return;

        // One frame more, so a listener that reports its own defeat on the same delay
        // (EscapeChaseRestart, if it ever runs without a manager) goes first with its own flags.
        cancelled = await UniTask.Yield(PlayerLoopTiming.Update, token).SuppressCancellationThrow();
        if (cancelled) return;

        // A manager that loaded meanwhile, or anything that handed control back, has dealt with it.
        if (CheckpointManager.Exists || player == null || !player.IsRecoveringFromCapture) return;

        Debug.LogWarning($"[{nameof(CaptureDefeatFallback)}] The player was captured with no CheckpointManager " +
                         "in the scene: nowhere to respawn, the capture ends the run.", player);

        if (ModuleManager.Exists) ModuleManager.Instance.ReportLoss();
        else GameResultManager.ReportLoss(0f, 0);
    }
}
