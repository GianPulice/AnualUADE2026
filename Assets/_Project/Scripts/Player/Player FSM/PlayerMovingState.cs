using UnityEngine;
using UnityEngine.InputSystem;
//using UnityEditor.Animations;

public class PlayerMovingState : BaseState<PlayerStateManager.EPlayerState>
{
    private PlayerStateManager playerStateManager;
    public PlayerMovingState(PlayerStateManager.EPlayerState key, PlayerStateManager stateManager) : base(key)
    {
        playerStateManager = stateManager;
    }

    public override void EnterState()
    {
        //Debug.Log("Enter Moving State");
        NextState = StateKey;
        playerStateManager.AudioEmitingZone.radius = playerStateManager.Movement.FootstepNoiseRadius;
    }

    public override void ExitState()
    {
        //Debug.Log("Exit Moving State");
        playerStateManager.SpeedMultiplier = 1;
        // A toggled sprint ends with the movement: stopping, crouching or hiding all leave here.
        GameInput.ReleaseSprint();
        if (NextState != PlayerStateManager.EPlayerState.Crouch)
        {
            playerStateManager.CurrentVelocity = 0;
            playerStateManager.AnimController.SetFloat("moveSpeed", playerStateManager.CurrentVelocity);
        }
    }

    public override void UpdateState()
    {
        if (playerStateManager.IsImmobilized)
        {
            NextState = PlayerStateManager.EPlayerState.Disabled;
        }
        if (playerStateManager.IsInteracting)
        {
            NextState = PlayerStateManager.EPlayerState.Interacting;
        }
        else if (playerStateManager.IsHidden)
        {
            NextState = PlayerStateManager.EPlayerState.Hidden;
        }
        else if (playerStateManager.IsCrouch)
        {
            NextState = PlayerStateManager.EPlayerState.Crouch;
        }
        // Not on the first airborne frame: the probe misreads single frames at the crest of a ramp,
        // and leaving here zeroes the speed and releases a toggled sprint. Inside the grace the
        // movement below keeps steering, and with gravity on it never lifts the body (see
        // PlayerStateManager.MoveVerticalSpeed), so a real fall still falls.
        else if (playerStateManager.HasLostGround)
        {
            NextState = PlayerStateManager.EPlayerState.Idle;
        }
        else
        {
            if (playerStateManager.InputDir != Vector3.zero)
            {
                // Sprint mechanic (chest penalty reduces the sprint multiplier — 1 while healthy)
                if (GameInput.SprintActive)
                {
                    playerStateManager.SpeedMultiplier = playerStateManager.Movement.SprintSpeedMultiplier * playerStateManager.SprintPenaltyFactor;
                    playerStateManager.AudioEmitingZone.radius = playerStateManager.Movement.RunNoiseRadius;
                }
                else
                {
                    playerStateManager.SpeedMultiplier = 1f;
                    playerStateManager.AudioEmitingZone.radius = playerStateManager.Movement.FootstepNoiseRadius;
                }

                playerStateManager.PlayerBody.forward = Vector3.Slerp(playerStateManager.PlayerBody.forward, playerStateManager.InputDir, Time.deltaTime * playerStateManager.Movement.RotationSpeed);
                float targetSpeed = playerStateManager.EffectiveMoveSpeed * playerStateManager.SpeedMultiplier;
                if (playerStateManager.CurrentVelocity < targetSpeed)
                {
                    playerStateManager.CurrentVelocity += playerStateManager.Movement.Acceleration * Time.deltaTime;
                }
                else
                {
                    playerStateManager.CurrentVelocity = targetSpeed;
                }
                playerStateManager.ApplyMoveVelocity(playerStateManager.MoveDir * playerStateManager.CurrentVelocity);
                // Feed the Animator the intent velocity (pre-cojera), not the physical one, so the
                // walk/run blend tree still switches to Run when the player sprints with a legs
                // penalty active. The character still moves at CurrentVelocity — only the anim
                // decision uses the un-penalized value.
                float animSpeed = playerStateManager.CurrentVelocity / Mathf.Max(playerStateManager.MoveSpeedPenaltyFactor, 0.01f);
                playerStateManager.AnimController.SetFloat("moveSpeed", animSpeed);
            }
            else
            {
                // Zero, not CurrentVelocity: this is the frame the input STOPPED, and
                // re-applying the old speed here hands the Rigidbody a full-speed push on
                // the way out. Idle zeroes it too, but only on its first UpdateState —
                // and StateManager runs a transition OR an update, never both, so that is
                // two frames later and the character has already slid.
                playerStateManager.CurrentVelocity = 0f;
                playerStateManager.ApplyMoveVelocity(Vector3.zero);
                NextState = PlayerStateManager.EPlayerState.Idle;
            }
        }
    }
}

