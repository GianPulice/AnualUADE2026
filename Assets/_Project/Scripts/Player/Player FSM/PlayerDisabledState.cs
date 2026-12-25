using UnityEngine;

/// <summary>
/// The player has been immobilized (today: captured by the Nemesis).
///
/// It only holds the pose. The end of the run is NOT triggered from here: that is done by
/// NemesisCatchState, which is the one that knows the timing of the capture animation.
/// </summary>
public class PlayerDisabledState : BaseState<PlayerStateManager.EPlayerState>
{
    private PlayerStateManager playerStateManager;

    public PlayerDisabledState(PlayerStateManager.EPlayerState key, PlayerStateManager stateManager) : base(key)
    {
        playerStateManager = stateManager;
    }

    /// <summary>
    /// The enter/exit trace, compiled out unless the scripting define <c>WIRED_PLAYER_FSM_LOGS</c> is
    /// set (Player Settings > Scripting Define Symbols). It used to log on every lock — every
    /// capture, explosion, reward box and wake-up — in builds too.
    /// </summary>
    [System.Diagnostics.Conditional("WIRED_PLAYER_FSM_LOGS")]
    private static void LogTransition(string message) => Debug.Log(message);

    public override void EnterState()
    {
        // Without this the first entry inherits NextState = default(EPlayerState) = Idle,
        // so GetNextState() bounces straight back out and the capture animation flickers.
        NextState = StateKey;

        LogTransition("Enter Disabled State");

        // Every capture path funnels through this state, so the locomotion parameters are
        // cleared HERE rather than in each source state's ExitState. Without it, a player
        // grabbed while crouch-walking keeps a non-zero moveSpeed -- PlayerCrouchState.ExitState
        // clears isCrouch but not the speed -- and the rig pops into the standing Walking blend
        // while the character is frozen mid-capture.
        //
        // Setting the parameters rather than forcing a CrossFade on purpose: the controller's
        // own transitions already resolve to Idle from these values, and hardcoding a state
        // name here would fight the state machine the moment someone renames it.
        Animator anim = playerStateManager.AnimController;
        anim.SetFloat("moveSpeed", 0f);
        anim.SetBool("isCrouch", false);
        anim.SetBool("isPushing", false);

        // NOTE: isTrapped is not referenced by any transition in PlayerController.controller, so
        // this has no visual effect. The grab animation does NOT hang off it: this state is
        // entered by every lock (a module exploding, the wake-up), not only by a capture, so
        // CaptureGrabStaging plays the Grabbed state itself, from PlayerEvents.OnPlayerCaptured.
        anim.SetBool("isTrapped", true);

        // Stop the body too, not just the blend. PlayerStateManager.TeleportTo already
        // zeroes velocity -- its own doc comment says it is there so the player does not
        // "keep sliding at the speed it was running at when the Nemesis grabbed it" -- but
        // that only runs at the respawn, after CheckpointManager.captureCutsceneDelay.
        // For that second and a half the player was still coasting while visually frozen.
        playerStateManager.CurrentVelocity = 0f;
        if (playerStateManager.RigBody != null)
        {
            playerStateManager.RigBody.linearVelocity  = Vector3.zero;
            playerStateManager.RigBody.angularVelocity = Vector3.zero;
        }
    }

    public override void ExitState()
    {
        LogTransition("Exit Disabled State");
        NextState = StateKey;
        playerStateManager.AnimController.SetBool("isTrapped", false);
    }

    public override void UpdateState()
    {
        // No longer terminal. CheckpointManager clears IsDisabled once it has moved the player
        // back to the active checkpoint, and that is the signal to hand control back — once the
        // stand-up that follows (if any) has played to its end.
        // Idle rather than the pre-capture state on purpose: the player has been teleported, so
        // resuming a crouch or a box interaction from the old position makes no sense.
        if (!playerStateManager.IsImmobilized)
        {
            NextState = PlayerStateManager.EPlayerState.Idle;
        }
    }
}
