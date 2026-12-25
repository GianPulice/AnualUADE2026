using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// The screen side of a reward box opening: everything that has to be taken when the shot starts
/// and given back, exactly once, when it ends — the player's control, the module clock, the camera,
/// the fog's centre, the camera blend and the Nemesis.
///
/// The same shape as <see cref="EscapeSequenceDirector"/>'s Begin/EndCinematic, kept small:
///   • the player is frozen with this cinematic's own lock (<see cref="PlayerStateManager.SetLock"/>),
///     so whatever else locks or frees the player meanwhile (a checkpoint respawn clears the shared
///     IsDisabled) neither releases it early nor is released by it;
///   • the module countdown is paused for the length of the shot (<see cref="ModuleManager.PauseTicking"/>,
///     a counted request, given back once in <see cref="End"/>): the player cannot act while it
///     plays, so its seconds are not theirs to lose;
///   • <see cref="CinematicState"/> turns look input off and shows the skip prompt;
///   • the shot is an <see cref="EscapeShotCamera"/> (any shot will do: it only goes live and locks
///     on a point), every cut is a hard cut, and the blend comes back two frames later — on the
///     player loop, not on the host, so a host switched off in those two frames cannot leave the
///     brain on Cut for good;
///   • the fog is measured from the shot, so the box is seen through the same fog as the gameplay
///     and its light and beacon carry it (WIR-040 for why not from the player);
///   • an active Nemesis is held where it stands (<see cref="NemesisStateManager.SetExternalHold"/>,
///     the Director's staged-entrance hold) with its stuck watchdog off. One that something else is
///     already holding is left alone, so this never releases someone else's hold.
///
/// Every host ends it on every way out (<see cref="PuzzleRewardBox"/> on the skip, the end and its
/// OnDisable; <see cref="NemesisGateEntrance"/> on its finish, an error and OnDestroy), which is what
/// keeps the lock and the clock pause balanced.
/// </summary>
public sealed class RewardBoxCinematic
{
    private PlayerStateManager lockedPlayer;
    private ModuleManager pausedModules;
    private EscapeShotCamera liveShot;
    private VisionRangeController fog;
    private Transform fogCentre;
    private CinemachineBrain brain;
    private CinemachineBlendDefinition previousBlend;
    private readonly List<NemesisStateManager> heldNemeses = new List<NemesisStateManager>();

    // The blend put back two frames after an End, at most one in flight, shared by every cinematic:
    // a Begin inside those two frames would otherwise read Cut as "the blend before the shot" and,
    // at its own End, put Cut back for good. It takes the pending blend over instead.
    private static CinemachineBrain pendingBrain;
    private static CinemachineBlendDefinition pendingBlend;
    private static CancellationTokenSource pendingRestore;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        pendingBrain = null;
        pendingBlend = default;
        pendingRestore = null;
    }

    public bool IsPlaying { get; private set; }

    /// <summary>Nothing else owns the screen or the player right now.</summary>
    public static bool ScreenIsFree()
    {
        PlayerStateManager player = PlayerRegistry.Current;
        return player != null &&
               !player.IsDisabled &&
               !CinematicState.IsPlaying &&
               !PauseManager.IsGameplayInputBlocked &&
               !LoadingScreen.IsLoading;
    }

    /// <summary>Takes the screen and goes live on <paramref name="shot"/>, locked on
    /// <paramref name="lookAt"/>. False (and nothing taken) when there is no player or no shot.</summary>
    public bool Begin(EscapeShotCamera shot, Transform lookAt, SO_RewardBoxConfig config)
    {
        if (config == null) return false;
        return Begin(shot, lookAt, config.Skippable, config.SkipPromptText);
    }

    /// <summary>The same, for a cinematic that is not a reward box (the Nemesis's entrance in Zona 2):
    /// the skip settings come from its own config.</summary>
    public bool Begin(EscapeShotCamera shot, Transform lookAt, bool skippable, string skipPromptText)
    {
        if (IsPlaying) return true;

        PlayerStateManager player = PlayerRegistry.Current;
        if (shot == null || player == null) return false;

        // This cinematic's own lock, released only in End.
        player.SetLock(this, true);
        lockedPlayer = player;

        if (ModuleManager.Exists)
        {
            pausedModules = ModuleManager.Instance;
            pausedModules.PauseTicking();
        }

        CinematicState.Begin(skippable, skipPromptText);
        HoldNemeses();

        brain = CinemachineBrain.ActiveBrainCount > 0 ? CinemachineBrain.GetActiveBrain(0) : null;
        if (brain != null)
        {
            previousBlend = BlendBeforeCut(brain);
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);
        }

        shot.GoLive(null);
        shot.LockOn(lookAt);
        liveShot = shot;

        fog = Object.FindAnyObjectByType<VisionRangeController>();
        fogCentre = Camera.main != null ? Camera.main.transform : null;
        if (fog != null && fogCentre != null) fog.SetCentreOverride(fogCentre);

        IsPlaying = true;
        return true;
    }

    /// <summary>Gives everything back. The blend comes back two frames later, on the player loop (see
    /// the class notes); with a <paramref name="host"/> that is null or being disabled it comes back
    /// at once, as before.</summary>
    public void End(MonoBehaviour host)
    {
        if (!IsPlaying) return;
        IsPlaying = false;

        if (liveShot != null) liveShot.Release();
        liveShot = null;

        if (fog != null && fogCentre != null) fog.ClearCentreOverride(fogCentre);
        fog = null;
        fogCentre = null;

        ReleaseNemeses();
        CinematicState.End();

        if (lockedPlayer != null) lockedPlayer.SetLock(this, false);
        lockedPlayer = null;

        // Only on the manager that took the request: a manager that went (and a new one since) owes
        // this cinematic nothing.
        if (pausedModules != null) pausedModules.ResumeTicking();
        pausedModules = null;

        // Put back after the brain has made the cut back to gameplay, or that cut would blend.
        if (brain != null)
        {
            if (host != null && host.isActiveAndEnabled) ScheduleBlendRestore(brain, previousBlend);
            else
            {
                FlushPendingRestore();
                brain.DefaultBlend = previousBlend;
            }
        }
        brain = null;
    }

    private void HoldNemeses()
    {
        heldNemeses.Clear();
        foreach (NemesisStateManager nemesis in Object.FindObjectsByType<NemesisStateManager>())
        {
            // Held even if something else already stops it (a door wait): holds have owners now,
            // so that one ending no longer releases the shot's.
            if (!nemesis.IsActive || !nemesis.IsAgentReady) continue;

            // Standing still with a path reads as wedged to the watchdog, which would repath and
            // then warp it away mid-shot (same reason as the Director's staged entrance).
            nemesis.PushStuckSuppression();
            nemesis.SetExternalHold(this, true);
            heldNemeses.Add(nemesis);
        }
    }

    private void ReleaseNemeses()
    {
        foreach (NemesisStateManager nemesis in heldNemeses)
        {
            if (nemesis == null) continue;
            nemesis.SetExternalHold(this, false);
            nemesis.PopStuckSuppression();
        }
        heldNemeses.Clear();
    }

    // ── Blend restore ──────────────────────────────────────────────────────────────

    /// <summary>The blend to put back when this shot ends: the one a restore still in flight on the
    /// same brain was going to put back (taken over, and that restore dropped), else the brain's own.</summary>
    private static CinemachineBlendDefinition BlendBeforeCut(CinemachineBrain target)
    {
        if (pendingRestore != null && pendingBrain == target)
        {
            CinemachineBlendDefinition blend = pendingBlend;
            CancelPendingRestore();
            return blend;
        }

        // A restore in flight on another brain: done now, it has nothing to do with this one.
        FlushPendingRestore();
        return target.DefaultBlend;
    }

    private static void ScheduleBlendRestore(CinemachineBrain target, CinemachineBlendDefinition blend)
    {
        FlushPendingRestore();

        pendingBrain = target;
        pendingBlend = blend;
        pendingRestore = CancellationTokenSource.CreateLinkedTokenSource(target.GetCancellationTokenOnDestroy());
        RestoreBlendLater(pendingRestore).Forget();
    }

    /// <summary>Two frames on, the blend goes back. Tied to the brain (destroyed: nothing to restore)
    /// and to nothing else, so no host being switched off can stop it.</summary>
    private static async UniTaskVoid RestoreBlendLater(CancellationTokenSource restore)
    {
        bool cancelled = await UniTask.DelayFrame(2, PlayerLoopTiming.Update, restore.Token)
                                      .SuppressCancellationThrow();

        if (!cancelled && pendingRestore == restore && pendingBrain != null)
            pendingBrain.DefaultBlend = pendingBlend;

        if (pendingRestore == restore)
        {
            pendingRestore = null;
            pendingBrain = null;
        }
        restore.Dispose();
    }

    /// <summary>A restore in flight is applied now and dropped.</summary>
    private static void FlushPendingRestore()
    {
        if (pendingRestore == null) return;
        if (pendingBrain != null) pendingBrain.DefaultBlend = pendingBlend;
        CancelPendingRestore();
    }

    /// <summary>A restore in flight is dropped without being applied (its own task disposes it).</summary>
    private static void CancelPendingRestore()
    {
        if (pendingRestore == null) return;
        CancellationTokenSource restore = pendingRestore;
        pendingRestore = null;
        pendingBrain = null;
        restore.Cancel();
    }
}
