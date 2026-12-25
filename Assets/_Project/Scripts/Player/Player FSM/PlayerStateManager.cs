using System.Collections.Generic;
using System.Security.Cryptography;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.UIElements;

public class PlayerStateManager : StateManager<PlayerStateManager.EPlayerState>
{
    // Components
    [SerializeField] private SO_Movement movement;
    [SerializeField] private Rigidbody rigBody;
    [SerializeField] private CapsuleCollider capsuleColl;
    [SerializeField] private BoxCollider boxColl;
    [SerializeField] private SphereCollider audioEmitingZone;
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private Transform orientation;
    [SerializeField] private Transform playerBody;
    [SerializeField] private Animator animController;

    public SO_Movement Movement { get => movement; set => movement = value; }
    public Rigidbody RigBody { get => rigBody; set => rigBody = value; }
    public CapsuleCollider CapsuleColl { get => capsuleColl; set => capsuleColl = value; }
    public BoxCollider BoxColl { get => boxColl; set => boxColl = value; }
    public SphereCollider AudioEmitingZone { get => audioEmitingZone; set => audioEmitingZone = value; }
    public Transform PlayerBody { get => playerBody; set => playerBody = value; }
    public Animator AnimController { get => animController; set => animController = value; }

    // Movement Variables
    [Tooltip("What counts as walkable ground. Ground + Props — NOT Default: this project keeps " +
             "ceilings and decorative shells there, and with Default in the mask the ground probe " +
             "treats them as floor.")]
    [SerializeField] private LayerMask groundLeyerMask;

    [Tooltip("What the player slides along instead of stopping dead against. Default + Ground + " +
             "Wall + Props + Ignore Raycast (the invisible player-only rails at drops and stair " +
             "edges).\n\n" +
             "Empty means no deflection at all, which is the pre-fix behaviour: you press into a " +
             "crate and stick to it. Tools > Nemesis > Validate Navigation Setup reports it.")]
    [SerializeField] private LayerMask obstacleMask;

    [Tooltip("What stops the player from standing back up out of a crouch. Leave empty to fall " +
             "back to Ground + Wall + Props (groundLeyerMask | obstacleMask); add Default here if " +
             "the level's low ceilings / crawl-space slabs sit on that layer.")]
    [SerializeField] private LayerMask standBlockMask;

    [SerializeField] private float groundAngleLimit;

    [Tooltip("Seconds the player must have been held up by something the ground probe does not " +
             "count as floor (a barrel's rim, a fallen beam, a prop the capsule hangs on by its " +
             "side) before it counts as floor anyway, so the player can walk off it. Walkable " +
             "ground under the feet counts at once; this delay only keeps a real fall or slide " +
             "from being taken for standing. See IsSupportedBelow.")]
    [SerializeField, Min(0.05f)] private float heldSupportSeconds = 0.3f;
    private float heldSupportTimer;

    [Tooltip("Tallest ledge the player walks straight up onto: a pallet lying on the floor, a sill, " +
             "a low step. Without it anything taller than a few centimetres stops the player dead, " +
             "because the rounded bottom meets its edge too steeply to count as floor. Only ground " +
             "the probe sees (groundLeyerMask) with room for the whole capsule on top is climbed, so " +
             "props and walls still block. Keep it under the capsule radius. 0 turns it off.")]
    [SerializeField, Min(0f)] private float maxStepHeight = 0.25f;
    private float stepTopY = float.NegativeInfinity;
    private float stepStartTime;

    [Tooltip("Seconds Moving keeps steering after the ground probe loses the floor, before it drops " +
             "to Idle. The probe misreads single frames at the crest of a ramp or the lip of a step, " +
             "and dropping to Idle costs the whole speed and a toggled sprint. A real fall lasts " +
             "longer and still ends in Idle with the fall animation. 0 drops at once, as before.")]
    [SerializeField, Min(0f)] private float airborneGraceSeconds = 0.1f;
    private float airborneTimer;

    /// <summary>The normal of the ramp the player is following, from the last CheckGround that
    /// solved a slope term. ApplyMoveVelocity re-solves the term with it when it deflects.</summary>
    private Vector3 slopeNormal = Vector3.up;

    private Vector3 inputDir = Vector3.zero;
    private Vector3 moveDir = Vector3.zero;
    private bool isGrounded = false;
    private float currentVelocity = 0f;
    private float speedMultiplier = 1f;
    private Vector3 nextPosition;
    private Vector3 nextDirection;

    public Vector3 InputDir { get => inputDir; set => inputDir = value; }
    public Vector3 MoveDir { get => moveDir; set => moveDir = value; }
    public bool IsGrounded { get => isGrounded; set => isGrounded = value; }

    /// <summary>
    /// Off the ground for longer than <see cref="airborneGraceSeconds"/>: what makes Moving give up
    /// and drop to Idle. IsGrounded alone flickers for a frame at the crest of a ramp or the lip of a
    /// step, and that one frame used to cost the whole speed (Moving's ExitState zeroes it) and a
    /// toggled sprint.
    /// </summary>
    public bool HasLostGround => !isGrounded && airborneTimer >= airborneGraceSeconds;
    public float CurrentVelocity { get => currentVelocity; set => currentVelocity = value; }
    public float SpeedMultiplier { get => speedMultiplier; set => speedMultiplier = value; }
    public Vector3 NextPosition { get => nextPosition; set => nextPosition = value; }
    public Vector3 NextDirection { get => nextDirection; set => nextDirection = value; }

    /// <summary>
    /// Where the camera actually looks: the rig's forward as Cinemachine last posed it, pitch
    /// included. Not the same as orientation.forward, the camera-to-player line the move keys walk
    /// along: the rig frames the player over the shoulder (the RotationComposer aims 0.8 m to the
    /// player's right), so the view points further right than that line, by an amount that shifts
    /// with the orbit. Anything that has to match what the screen shows, like which way is "up"
    /// on it, reads this one.
    /// </summary>
    public Vector3 ViewForward => cameraTransform != null ? cameraTransform.forward : Vector3.zero;

    // State booleans
    [SerializeField] private bool isInteracting = false;
    private bool isCrouch = false;
    // crouch->stand was requested but a low ceiling was in the way; honoured the frame it clears.
    private bool wantsToStand = false;
    // The shared lock: the capture's (OnCaptured, released by CheckpointManager's respawn) and every
    // caller that writes IsDisabled directly. See IsDisabled.
    private bool isDisabled = false;

    // Locks with an owner (SetLock / DisableKeepingCrouch(owner)): each is dropped only by its own
    // owner, so one system's release never frees the player under another's shot.
    private readonly HashSet<object> lockOwners = new HashSet<object>();

    // An owner that is a destroyed Unity object can never release: dropped on the next Update.
    private static readonly System.Predicate<object> IsDeadOwner =
        owner => owner is UnityEngine.Object unityObject && unityObject == null;

    // Latched by DisableKeepingCrouch for the length of that one lock; see HoldsCrouchPose.
    private bool holdsCrouchPose = false;

    public bool IsInteracting { get => isInteracting; set => isInteracting = value; }
    public bool IsCrouch { get => isCrouch; set => isCrouch = value; }

    /// <summary>
    /// The player is locked: no movement, the FSM in Disabled. True while the shared lock is set OR
    /// any owner holds one (<see cref="SetLock"/>).
    ///
    /// Writing it sets or clears the SHARED lock only — the capture's, and the one every older caller
    /// takes with <c>IsDisabled = true / false</c>. Clearing it does not drop an owner's lock: that
    /// is the point. <see cref="CheckpointManager"/> clears it at every respawn, and when the shared
    /// lock was all there was, a module explosion's shot (or a reward box opening) that started while
    /// the player lay captured lost its lock half-way through and the player got up mid-shot. Those
    /// systems hold an owner's lock now, which only they release.
    /// </summary>
    public bool IsDisabled
    {
        get => isDisabled || lockOwners.Count > 0;
        set
        {
            isDisabled = value;
            // The hold belongs to the lock that asked for it: the next lock (a capture) starts without.
            if (!IsDisabled) holdsCrouchPose = false;
        }
    }

    /// <summary>
    /// Takes (<paramref name="locked"/> true) or gives back this owner's lock on the player — the same
    /// lock as <see cref="IsDisabled"/>, but one nobody else can release: the player stays still while
    /// any owner holds one or the shared lock is set. Idempotent per owner. The pattern of
    /// <see cref="NemesisStateManager.SetExternalHold"/>. An owner that is a Unity object and is
    /// destroyed without releasing is dropped on the next frame, so a lost release cannot lock the
    /// player for good.
    /// </summary>
    public void SetLock(object owner, bool locked)
    {
        if (owner == null) return;

        if (locked) lockOwners.Add(owner);
        else lockOwners.Remove(owner);

        if (!IsDisabled) holdsCrouchPose = false;
    }

    /// <summary>Whether <paramref name="owner"/> holds a lock on the player (<see cref="SetLock"/>).</summary>
    public bool HoldsLock(object owner) => owner != null && lockOwners.Contains(owner);

    /// <summary>
    /// The player is locked and staying crouched on purpose, because <see cref="DisableKeepingCrouch"/>
    /// found no room to stand. <see cref="PlayerCrouchState"/> reads it to freeze in place instead of
    /// handing over to Disabled. False for every other lock.
    /// </summary>
    public bool HoldsCrouchPose => IsDisabled && holdsCrouchPose;

    // ── Hiding ──────────────────────────────────────────────────────────────────
    //
    // The player only ever holds the REFERENCE. Everything about getting in and out — the poses,
    // the interior camera, freezing the body, and undoing all of it on a capture, a respawn or a
    // scene unload — belongs to HidingSpot, and what the player does while inside belongs to
    // PlayerHiddenState. This is the seam between the three, and nothing else.

    private HidingSpot currentHidingSpot;
    private bool debugHidden;
    private bool hidingTransition;

    /// <summary>
    /// The spot the player is inside, or null. WHICH spot it is, and not just "am I hidden", is
    /// what the Nemesis needs to be able to walk up to a locker and open it (plan §3.1): with a
    /// bare bool the monster can know you vanished and still have nowhere to look.
    /// </summary>
    public HidingSpot CurrentHidingSpot => currentHidingSpot;

    /// <summary>
    /// True while the Nemesis's vision has to treat the player as gone. Derived, not stored:
    /// a spot that released without clearing a separate flag is the exact bug this replaces.
    /// </summary>
    public bool IsHidden => currentHidingSpot != null || debugHidden;

    /// <summary>
    /// Hidden with no spot at all — the F10 console's Hide toggle, so that the monster's vision
    /// can be exercised in a scene with no hiding spot built in it yet. It is a debug affordance
    /// and nothing in the game should write it.
    /// </summary>
    public bool DebugHidden { get => debugHidden; set => debugHidden = value; }

    /// <summary>
    /// True while the climb-in or climb-out animation is playing: the player cannot move and is
    /// STILL FULLY VISIBLE. That window is what the Nemesis's "I saw you climb in" rule reads —
    /// see <see cref="HidingSpot"/>.
    /// </summary>
    public bool IsHidingTransition => hidingTransition;

    /// <summary>Called by <see cref="HidingSpot"/> only, at both ends of the transition.</summary>
    public void SetHidingTransition(bool active) => hidingTransition = active;

    // ── Frozen by a scene shot ──────────────────────────────────────────────────

    private bool inputFrozen;

    /// <summary>
    /// True while a scripted shot of the level holds the player still (<see cref="LookDownTrigger"/>):
    /// no walking, and <see cref="PlayerCameraController"/> stops reading look input so control comes
    /// back facing the way it was left. Unlike <see cref="IsHidingTransition"/> the Nemesis reads
    /// nothing from it, and unlike <see cref="IsImmobilized"/> it does not send the FSM to Disabled.
    /// </summary>
    public bool IsInputFrozen => inputFrozen;

    /// <summary>Called by <see cref="LookDownTrigger"/> only, at both ends of the shot.</summary>
    public void SetInputFrozen(bool frozen) => inputFrozen = frozen;

    /// <summary>
    /// Called by <see cref="HidingSpot"/> only: once when the player is in, once with null on
    /// every way back out. Not a property with a setter, because "anyone can assign this" is how
    /// the old loose IsHidden bool ended up with two writers and no owner.
    /// </summary>
    public void SetHidingSpot(HidingSpot spot) => currentHidingSpot = spot;

    // ── Breath (hidden only) ──────────────────────────────────────────────
    //
    // Written by PlayerHiddenState only; read by what the player perceives of it — the breathing
    // audio (HiddenBreathing) and the HUD meter (BreathHoldMeterView). Neither of those is allowed
    // to touch the noise emitter, which stays the hidden state's business.

    /// <summary>True while the player is holding their breath inside a spot.</summary>
    public bool IsHoldingBreath { get; internal set; }

    /// <summary>
    /// Air left in the lungs, 1 = full, 0 = the forced exhale. Drains while holding and refills
    /// over <see cref="SO_HidingData.BreathRecoverySeconds"/> after. Stays 1 when the hiding data
    /// sets no hold limit.
    /// </summary>
    public float BreathAir { get; internal set; } = 1f;

    /// <summary>
    /// Raised on the involuntary exhale: letting go of the hold, or the lungs giving out. The
    /// argument is true when the lungs gave out (the loud, ragged one).
    /// </summary>
    public event System.Action<bool> OnBreathExhaled;

    internal void RaiseBreathExhaled(bool forced) => OnBreathExhaled?.Invoke(forced);

    /// <summary>
    /// True while the player cannot act: disabled (captured, wake-up, explosion) or lying down /
    /// getting up. The FSM states go to Disabled on this, not on <see cref="IsDisabled"/> alone.
    /// </summary>
    public bool IsImmobilized => IsDisabled || IsStandingUp;

    // ── Stand-up animations ─────────────────────────────────────────────────────
    //
    // Two ways the player gets up off the floor: at the start of the level, during the wake-up
    // cinematic's camera pan, and at the checkpoint after the Nemesis caught it. Both go through
    // the same two steps — HoldLyingPose (on the first frame of the clip, behind a black screen)
    // and PlayStandUp (once the screen is revealed) — and keep the player immobilized until the
    // clip has played to its last frame. Pause stays available throughout.
    //
    // The states are added to PlayerController by Tools > Player > Setup Stand-Up Animations. With
    // a controller that does not have them, nothing here locks the player: everything behaves as
    // it did before the stand-ups existed.

    public enum EStandUp
    {
        Init,           // Start of the level, with the wake-up cinematic.
        AfterCapture,   // At the checkpoint, after the Nemesis caught the player.
        AfterFall,      // After a knockdown from a high fall (see UpdateFalling). Plays Init's clip.
    }

    // Knocked: on the floor after a high fall, the impact playing and then lying still, until
    // TickStandUp starts the stand-up. Counts as standing up: the player is immobilized throughout.
    private enum EStandUpPhase { None, Lying, Playing, Knocked }

    [Header("Ground clearance")]
    [Tooltip("PSX blocks the model always sits above the floor. Every clip rests the soles on the " +
             "floor (within 1 mm), and at zero clearance the PSX filter eats the bottom of the " +
             "shoe: it reads as the feet sinking into the floor. A block is about 2 cm at the " +
             "gameplay camera distance and under 1 cm in close shots, so the lift follows the " +
             "camera's distance and field of view. Read every frame: tune it in Play. 0 = off.")]
    [SerializeField, Range(0f, 2f)] private float groundClearanceBlocks = 1f;

    [Tooltip("Rows of the PSX filter's pixel grid. Must match _PixelSize on PS1Effect.mat.")]
    [SerializeField, Min(1)] private int psxRows = 256;

    // Cap on that lift, for far cameras (a security shot across the level), where a block is big
    // enough that one of them would read as the player floating.
    private const float MaxGroundClearance = 0.05f;

    [Header("Stand-up animations")]
    [Tooltip("Animator state played when the player gets up at the start of the level, during the " +
             "wake-up cinematic's camera pan.")]
    [SerializeField] private string initStandUpState = "Init Stand Up";

    [Tooltip("Animator state played when the player gets up at the checkpoint after a capture.")]
    [SerializeField] private string captureStandUpState = "Standing Up";

    [Tooltip("Seconds after the Nemesis finishes repositioning before the capture stand-up starts " +
             "on its own, in case the capture fade never reports the reveal (no LevelUI loaded).")]
    [SerializeField, Min(0f)] private float captureStandUpFallback = 2.5f;

    [Tooltip("Scenes where the player gets up at the start of the level (the one New Game loads). " +
             "Anywhere else it starts standing, so test scenes do not wait for the whole clip. The " +
             "capture stand-up plays in every scene.")]
    [SerializeField] private string[] initStandUpScenes = { "WIRED_Zona1_Blockout" };

    [Tooltip("Seconds a stand-up may run past the end of its clip before control is handed back " +
             "anyway. Safety net only: normally control comes back on the clip's last frame.")]
    [SerializeField, Min(1f)] private float standUpTimeout = 3f;

    [Tooltip("Metres the model is raised AT LEAST while the player lies on the floor and gets up. " +
             "The ground clearance above covers it at gameplay distance; this keeps the close, low " +
             "stand-up shots as they were tuned. It comes back down with the blend into Idle. 0 = off.")]
    [SerializeField, Range(0f, 0.05f)] private float standUpGroundClearance = 0.012f;

    private EStandUpPhase standUpPhase = EStandUpPhase.None;
    private EStandUp standUpKind;
    private int standUpStateHash;
    private float standUpElapsed;
    private float standUpClipSeconds;
    private float captureFallbackAt = -1f;
    private bool initStandUpHandled;

    // The model root's authored height, and how much of standUpGroundClearance is applied right
    // now (1 = fully raised). See UpdateModelHeight.
    private float modelRestHeight;
    private float standUpClearanceWeight;

    // True while this player holds a ModuleManager.PauseTicking from a capture: from the grab,
    // through the black screen and the respawn, until the stand-up ends and control is back.
    private bool captureTimerPaused;

    // Same span as captureTimerPaused, but independent of ModuleManager: from the grab until the
    // stand-up ends and control is back. HUD that must get out of the way of a capture polls it.
    private bool recoveringFromCapture;

    /// <summary>True from the Nemesis grab, through the black screen and the respawn, until the
    /// player is back on their feet with control — the same moment the module timer resumes.</summary>
    public bool IsRecoveringFromCapture => recoveringFromCapture;

    /// <summary>True while the player is lying on the floor or getting up.</summary>
    public bool IsStandingUp => standUpPhase != EStandUpPhase.None;

    /// <summary>True during the level-start stand-up only — the one the wake-up skip can cut.</summary>
    public bool IsWakeUpStandingUp => IsStandingUp && standUpKind == EStandUp.Init;

    /// <summary>True during the checkpoint stand-up after a capture: lying down or getting up.</summary>
    public bool IsCaptureStandingUp => IsStandingUp && standUpKind == EStandUp.AfterCapture;

    /// <summary>
    /// How far through the stand-up the player is: 0 while lying (and on the first frames), then
    /// the clip's normalized time, 1 once it is over. Camera shots sync to it instead of a timer, so
    /// changing the clip or its speed keeps them in step.
    /// </summary>
    public float StandUpProgress { get; private set; }

    /// <summary>
    /// Seconds until the playing stand-up reaches its last frame; 0 while lying, on its first frames
    /// (before the Animator reports the state) and once it is over.
    /// </summary>
    public float StandUpSecondsLeft { get; private set; }

    // ── Moving floors ─────────────────────────────────────────────────────

    /// <summary>
    /// The platform currently carrying the player, or null.
    ///
    /// Set by <see cref="MovingPlatform"/> from its boarding trigger. It exists because
    /// <see cref="CheckGround"/> answers "am I standing on something?" with a layer mask, and a
    /// freight elevator cabin is not on a layer that mask contains: it sits on Interactable so the
    /// crosshair can still pick up the ride button travelling with it, and the NavMesh bake
    /// deliberately leaves it out. Riding it up therefore made the ground probe MISS -- there is
    /// nothing on Ground or Default within two metres below a cabin a storey in the air -- and the
    /// player was never grounded again. PlayerMovingState bounces straight back to Idle while
    /// !IsGrounded, so the character stood in the lift completely unable to move, which is the
    /// reported "press the montacargas button and the player loses his inputs".
    ///
    /// A reference and not a counter, because a platform destroyed mid-ride would leak a count
    /// that nothing ever gives back, while Unity's own null semantics make a destroyed one read as
    /// null here for free.
    /// </summary>
    private MovingPlatform carrier;

    /// <summary>Whether a moving platform is carrying the player right now.</summary>
    public bool IsCarriedByPlatform => carrier != null;

    /// <summary>Called by <see cref="MovingPlatform"/> when the player boards it.</summary>
    public void SetCarrier(MovingPlatform platform) => carrier = platform;

    /// <summary>
    /// Called by <see cref="MovingPlatform"/> when the player steps off it. Ignores a platform
    /// that is not the one carrying us, so two overlapping cabins cannot clear each other's claim.
    /// </summary>
    public void ClearCarrier(MovingPlatform platform)
    {
        if (ReferenceEquals(carrier, platform)) carrier = null;
    }

    // ── Box pushing ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Rigidbody of the box the player is holding, or null. Set by <see cref="PushableBox"/> on
    /// grab and cleared on release. PlayerBoxInteractingState needs it because only a forward push
    /// moves the box by contact — pulling it back or sliding it sideways means driving the box
    /// directly, alongside the player.
    /// </summary>
    public Rigidbody PushedBox { get; private set; }

    /// <summary>Called by <see cref="PushableBox"/> when the player grabs it.</summary>
    public void SetPushedBox(Rigidbody box)
    {
        PushedBox = box;
        releasedBox = null;   // a new grab ends any hold left by the last release
    }

    /// <summary>
    /// Called by <see cref="PushableBox"/> on release. Ignores a box that is not the one held, same
    /// reasoning as <see cref="ClearCarrier"/>.
    /// </summary>
    public void ClearPushedBox(Rigidbody box)
    {
        if (!ReferenceEquals(PushedBox, box)) return;
        PushedBox = null;

        // Letting go with the push key still down used to walk the player straight into the box
        // they had just released, playing the walk against it — it read as "E did not let go".
        // Until the keys are released (or turned away from it), walking into it is held back.
        releasedBox = box;
    }

    // The box just let go of while a direction may still be held, or null. Walking into it is held
    // back until the move input goes neutral or turns off it — see HoldBackIntoReleasedBox.
    private Rigidbody releasedBox;

    // Inputs pointing within ~40° of the released box count as walking into it. A diagonal off its
    // face (W+A, W+D) is not held: it slides along the box like against any wall.
    private const float IntoReleasedBoxDot = 0.75f;

    /// <summary>
    /// <paramref name="direction"/>, or zero while it still walks into the box just released with
    /// the key held. The hold ends for good once the move input goes neutral or points away from
    /// the box, so a player who means to walk off — sideways, back, or anywhere after letting go of
    /// the keys — is never held: only the press that was pushing the box stops short of it.
    /// </summary>
    private Vector3 HoldBackIntoReleasedBox(Vector2 move, Vector3 direction)
    {
        if (releasedBox == null) return direction;

        if (move.sqrMagnitude < 0.01f)
        {
            releasedBox = null;
            return direction;
        }

        Vector3 toBox = releasedBox.position - transform.position;
        toBox.y = 0f;
        if (toBox.sqrMagnitude > 0.0001f && Vector3.Dot(direction, toBox.normalized) > IntoReleasedBoxDot)
            return Vector3.zero;

        releasedBox = null;
        return direction;
    }

    /// <summary>
    /// World-space direction PlayerBoxInteractingState is moving the box this frame, or zero when
    /// it is not. PushableBox gates its push loop sound on it.
    /// </summary>
    public Vector3 PushDirection { get; set; }

    // ── Module penalties ────────────────────────────────────────────────────────
    //
    // These factors are multiplied into the movement calculations in Moving/Crouch. They stay at
    // 1 while the corresponding module has not exploded, so the player moves normally. When a
    // module explodes, ModuleEvents.OnPenaltyApplied fires (after the explosion cinematic) and ApplyPenalty routes
    // the effect into the correct factor. Effects are permanent for the rest of the run — there
    // is no method to clear them by design (spec §1.1).
    //
    // Legs (M1): MoveSpeedPenaltyFactor drops to cojeraMultiplier (e.g. 0.6 → 40% slower).
    // Chest (M2): SprintPenaltyFactor drops by sprintReduction (e.g. 0.25 → sprint 25% weaker).
    // Head (M3): sets IsBlindnessActive true; the overlay itself is driven by
    //            BlindnessOverlayView, which listens to ModuleEvents.OnPenaltyApplied on its own.

    public float MoveSpeedPenaltyFactor { get; private set; } = 1f;
    public float SprintPenaltyFactor { get; private set; } = 1f;
    public bool IsBlindnessActive { get; private set; } = false;

    public bool LegsPenaltyActive => MoveSpeedPenaltyFactor < 1f;
    public bool ChestPenaltyActive => SprintPenaltyFactor < 1f;
    public bool HeadPenaltyActive => IsBlindnessActive;

    // The capsule's authored radius (0.3 on the shipped prefab), cached once so
    // RefreshCapsuleRadius always has a real value to restore to, whatever order crouch and the
    // legs penalty toggle in.
    private float baseCapsuleRadius;

    /// <summary>
    /// Widens the capsule (WIR-025) while crouched or once the legs module has exploded — the two
    /// poses whose arm-for-balance / limp reach swings past the standard radius — and restores it
    /// the moment neither applies any more. Called from PlayerCrouchState's Enter/Exit and from
    /// ApplyPenalty's Legs case; safe to call at any time since it only ever reads current state.
    /// </summary>
    public void RefreshCapsuleRadius()
    {
        if (capsuleColl == null || movement == null) return;

        capsuleColl.radius = (IsCrouch || LegsPenaltyActive) ? movement.WideStanceRadius : baseCapsuleRadius;
    }

    // ── Injured locomotion (M1) ─────────────────────────────────────────────────
    //
    // The legs penalty already slows the player down; these clips are what make it read on
    // screen. Once M1 explodes the normal Idle/Walking/Running clips are replaced in place by their
    // injured versions, for the rest of the run.
    //
    // The swap goes through an AnimatorOverrideController and NOT through a second
    // AnimatorController, because assigning Animator.runtimeAnimatorController rebinds the
    // Animator: every parameter drops back to its default and the state machine restarts from the
    // default state. isCrouch / isPushing / isTrapped are written once on state enter and would be
    // silently lost, and the character would pop back to Idle mid-stride. Overriding the clips of a
    // controller the Animator is ALREADY running changes neither.

    [Tooltip("Hurt idle that replaces the Idle clip once the legs module (M1) explodes. " +
             "Leave empty to keep the healthy animation.")]
    [SerializeField] private AnimationClip injuredIdleClip;

    [Tooltip("Limping walk that replaces the Walking clip once the legs module (M1) explodes. " +
             "Leave empty to keep the healthy animation — the speed penalty still applies.")]
    [SerializeField] private AnimationClip injuredWalkClip;

    [Tooltip("Limping run that replaces the Running clip once the legs module (M1) explodes. " +
             "Leave empty to keep the healthy animation — the speed penalty still applies.")]
    [SerializeField] private AnimationClip injuredRunClip;

    // Names of the ORIGINAL clips inside Idle.fbx / Walking.fbx / Running.fbx, which is what an
    // AnimatorOverrideController keys on — not the names of the Animator states that play them.
    private const string IDLE_CLIP_NAME = "Idle";
    private const string WALK_CLIP_NAME = "Walking";
    private const string RUN_CLIP_NAME = "Running";
    private const string LEGS_HURT_PARAM = "isLegsHurt";

    // Animator state the stand-ups hand over to, and the one skipping jumps to.
    private const string IDLE_STATE_NAME = "Idle";

    /// <summary>
    /// The override controller wrapped around the Animator's own controller in Awake, so the clip
    /// swap later costs no rebind. Null when no injured clip is wired up, in which case the
    /// Animator keeps running the original controller untouched.
    /// </summary>
    private AnimatorOverrideController clipOverrides;

    /// <summary>Base move speed after applying the legs penalty. States multiply by their own
    /// SpeedMultiplier on top (1 walk, 1.5 sprint, crouchSpeedMultiplier crouch).</summary>
    public float EffectiveMoveSpeed => movement != null ? movement.MoveSpeed * MoveSpeedPenaltyFactor : 0f;

    // ── Locomotion cadence ──────────────────────────────────────────────────────

    [Header("Locomotion cadence")]
    [Tooltip("Playback speed range of the walk / run / crouch-walk clips. They play at " +
             "(actual speed / the gait's target speed), clamped to this, so the legs — and the " +
             "footsteps, which are events on the footfall frames — keep time with how fast the " +
             "player really moves. 1 at a steady gait. The floor keeps a player pressing into a " +
             "wall from moonwalking in slow motion; the ceiling is headroom, a player rarely " +
             "outruns its own target.")]
    [SerializeField] private Vector2 locomotionAnimSpeedRange = new Vector2(0.6f, 1.3f);

    [Tooltip("How fast the playback speed follows the velocity (1/s). Higher = snappier.")]
    [SerializeField, Min(0.1f)] private float locomotionAnimSpeedSharpness = 10f;

    // Float, default 1, driving the Speed Multiplier of Walking, Running and Crouched Walking.
    private const string LOCOMOTION_SPEED_PARAM = "locomotionSpeed";
    private static readonly int LocomotionSpeedHash = Animator.StringToHash(LOCOMOTION_SPEED_PARAM);
    private bool hasLocomotionSpeedParam;
    private float locomotionAnimSpeed = 1f;

    // ── Falling ─────────────────────────────────────────────────────────────────

    [Header("Falling")]
    [Tooltip("Downward speed (m/s) the body must pass, with no floor within reach of the ground " +
             "probe (~1 m under the feet), before the Falling animation plays. Stepping off a " +
             "pallet or a stair never gets there: the probe still sees the floor below.")]
    [SerializeField, Min(0f)] private float fallMinSpeed = 1.5f;

    [Tooltip("Seconds the player must have been dropping like that before the Falling animation " +
             "starts, so a one-frame miss of the probe on an edge does not flash it.")]
    [SerializeField, Min(0f)] private float fallDelay = 0.1f;

    [Tooltip("Metres from the last floor the feet stood on to where they land, from which the " +
             "player hits the floor face down, lies there and gets up with the level-start stand-up " +
             "(the drop into the bag pit at the start of Zona 2 is 3.3 m). Shorter falls land on " +
             "their feet.")]
    [SerializeField, Min(0f)] private float fallKnockdownHeight = 2f;

    [Tooltip("Seconds the player stays on the floor after a knockdown, from touchdown (the impact " +
             "itself takes ~1.2 s of it), before getting up.")]
    [SerializeField, Min(0f)] private float fallLyingSeconds = 3f;

    [Tooltip("Blend from the body lying after the impact into the stand-up's first frame, in seconds. " +
             "Both are the same face-down pose, so this only smooths the arms and legs.")]
    [SerializeField, Min(0f)] private float fallStandUpBlend = 0.4f;

    [Tooltip("Animator state played to get up after a knockdown: Init Stand Up's clip in a state of " +
             "its own, so it can run faster than the level-start wake-up.")]
    [SerializeField] private string fallStandUpState = "Fall Stand Up";

    [Tooltip("Seconds getting up after a knockdown takes, start to finish. The clip is the " +
             "level-start one (11.4 s) sped up to fit. 0 = its own speed.")]
    [SerializeField, Min(0f)] private float fallStandUpSeconds = 5f;

    // Bools, driving Idle / Walking / Running → Falling → Idle or Falling Impact. Built by
    // PlayerFallingSetup. isKnockedDown is set on touchdown from a high fall, and cleared once the
    // stand-up has taken over (or the knockdown is dropped).
    private const string FALLING_PARAM = "isFalling";
    private const string KNOCKED_DOWN_PARAM = "isKnockedDown";
    // Float, Fall Stand Up's speed multiplier. Clip whose length sets it: see FallStandUpSpeed.
    private const string FALL_STAND_UP_SPEED_PARAM = "fallStandUpSpeed";
    private const string FALL_STAND_UP_CLIP = "Init Stand Up (Player Rig)";
    private static readonly int FallingHash = Animator.StringToHash(FALLING_PARAM);
    // Must match PlayerFallingSetup.FallingStateName.
    private static readonly int FallingStateHash = Animator.StringToHash("Falling");
    private static readonly int KnockedDownHash = Animator.StringToHash(KNOCKED_DOWN_PARAM);
    private static readonly int FallStandUpSpeedHash = Animator.StringToHash(FALL_STAND_UP_SPEED_PARAM);
    private bool hasFallingParam;
    private bool hasKnockedDownParam;
    private bool isFalling;
    private bool knockedDownParam;
    private float fallTimer;

    // Height of the last floor the feet stood on: the fall is measured from there.
    private float fallTopY;

    /// <summary>
    /// True when CheckGround found the feet actually on something this frame: grounded and not
    /// hovering over it. The fall ends here, not on <see cref="isGrounded"/>, which already comes
    /// back a metre before touchdown.
    /// </summary>
    private bool feetOnGround;

    /// <summary>True while the Falling animation is playing: the player is in a real drop.</summary>
    public bool IsFalling => isFalling;

    public enum EPlayerState
    {
        Idle,
        Moving,
        Crouch,
        Interacting,
        Hidden,
        Disabled,
    }
    /// <summary>Name of the bare Transform used as the camera-relative input pivot.</summary>
    private const string ORIENTATION_CHILD_NAME = "Placeholder forward direction";

    void Awake()
    {
        ResolveHierarchyReferences();
        if (!ValidateReferences())
        {
            // Disabled rather than left running: every reference below is dereferenced either by
            // InputUpdate/CheckGround each frame or by the states themselves, so carrying on would
            // bury the real cause under a NullReferenceException per frame. A disabled component
            // also never gets Start(), so the FSM cannot enter a state with half its wiring.
            enabled = false;
            return;
        }

        // The box collider is the push hitbox and only belongs on while PlayerBoxInteractingState
        // runs (it enables it on enter, disables it on exit). Left on, it sticks out ~0.2m past
        // the capsule in front of the chest, where the obstacle CapsuleCast in ApplyMoveVelocity
        // cannot see it: that box hits walls and props first, with default friction and square
        // corners, and the player snags on them instead of sliding.
        boxColl.enabled = false;

        // Read before anything (crouch, a legs penalty already restored from a save) has a chance
        // to widen it — see RefreshCapsuleRadius.
        baseCapsuleRadius = capsuleColl.radius;

        // Same idea: before the ground clearance raises it — see UpdateModelHeight.
        modelRestHeight = playerBody.localPosition.y;

        SetupClipOverrides();
        hasLocomotionSpeedParam = HasAnimatorParameter(LOCOMOTION_SPEED_PARAM, AnimatorControllerParameterType.Float);
        hasFallingParam = HasAnimatorParameter(FALLING_PARAM, AnimatorControllerParameterType.Bool);
        hasKnockedDownParam = HasAnimatorParameter(KNOCKED_DOWN_PARAM, AnimatorControllerParameterType.Bool);
        fallTopY = transform.position.y;

        InitializeStates();

        // Registered in Awake and not in OnEnable so that consumers waking up in their own
        // Awake/Start already find the player. The registry is a static class precisely so
        // this cannot depend on another object's initialisation order.
        PlayerRegistry.Register(this);

        // Awake/OnDestroy and not OnEnable/OnDisable: the validation failure above sets
        // enabled = false, and Unity then never calls OnEnable — the subscription would be
        // skipped while OnDisable still ran the '-=', which is the classic asymmetric-handler
        // bug. OnDestroy always runs, so this pair cannot come apart.
        ModuleEvents.OnPenaltyApplied += HandleModuleExploded;
        CaptureFadeView.OnCaptureRevealed += HandleCaptureRevealed;
        NemesisEvents.OnCaptureResolved += HandleCaptureResolved;
    }

    /// <summary>
    /// Fills in any reference the prefab left empty by looking it up in the player's own
    /// hierarchy.
    ///
    /// This is what makes the character model swappable: dropping a new rig in and deleting the
    /// old one leaves playerBody, animController and boxColl pointing at a destroyed object, and
    /// they get picked up again from here instead of having to be re-dragged by hand.
    ///
    /// Runs from Awake and not Start on purpose — StateManager.Start() immediately calls
    /// EnterState(), and PlayerIdleState.EnterState() already dereferences AudioEmitingZone, so
    /// resolving in Start would be one step too late.
    /// </summary>
    private void ResolveHierarchyReferences()
    {
        // Explicit '== null' and not '??=': a field pointing at a destroyed object is only null
        // through UnityEngine.Object's overloaded operator, which '??=' does not use — it would
        // happily keep the dead reference, which is the exact case this method exists for.
        // includeInactive is on because the noise emitter is toggled off by the idle/crouch states
        // and would otherwise be invisible to the lookup.
        if (rigBody == null)          rigBody          = GetComponent<Rigidbody>();
        if (capsuleColl == null)      capsuleColl      = GetComponent<CapsuleCollider>();
        if (boxColl == null)          boxColl          = GetComponentInChildren<BoxCollider>(true);
        if (audioEmitingZone == null) audioEmitingZone = GetComponentInChildren<SphereCollider>(true);
        if (animController == null)   animController   = GetComponentInChildren<Animator>(true);

        // The Animator sits on the model root, which is the same object playerBody points at, so
        // the two resolve together and swapping a model only has to get the Animator right.
        if (playerBody == null && animController != null) playerBody = animController.transform;

        // cameraTransform is the Cinemachine rig, not the rendering Camera — that one lives in
        // another scene entirely and would not be found from here.
        if (cameraTransform == null)
        {
            CinemachineCamera vcam = GetComponentInChildren<CinemachineCamera>(true);
            if (vcam != null) cameraTransform = vcam.transform;
        }

        // Nothing identifies the orientation pivot but its name: it is a bare Transform used as
        // scratch space for the camera-relative input basis, with no component to search for.
        if (orientation == null) orientation = FindChildByName(ORIENTATION_CHILD_NAME);
    }

    private Transform FindChildByName(string childName)
    {
        Transform[] candidates = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < candidates.Length; i++)
        {
            if (candidates[i].name == childName) return candidates[i];
        }
        return null;
    }

    /// <summary>
    /// Reports everything still unresolved in one message instead of letting each one surface as
    /// its own NullReferenceException later. Returns false if the player cannot run.
    /// </summary>
    private bool ValidateReferences()
    {
        List<string> missing = new List<string>();

        // movement is an asset and not part of the hierarchy, so it can only ever be reported.
        if (movement == null)         missing.Add(nameof(movement));
        if (rigBody == null)          missing.Add(nameof(rigBody));
        if (capsuleColl == null)      missing.Add(nameof(capsuleColl));
        if (boxColl == null)          missing.Add(nameof(boxColl));
        if (audioEmitingZone == null) missing.Add(nameof(audioEmitingZone));
        if (cameraTransform == null)  missing.Add(nameof(cameraTransform));
        if (orientation == null)      missing.Add(nameof(orientation));
        if (playerBody == null)       missing.Add(nameof(playerBody));
        if (animController == null)   missing.Add(nameof(animController));

        // Not fatal, but a mask of Nothing makes CheckGround fail every frame and the player
        // silently never becomes grounded, which reads as "movement is broken" and not as a
        // configuration mistake.
        if (groundLeyerMask.value == 0)
        {
            Debug.LogWarning($"[{nameof(PlayerStateManager)}] '{name}' has an empty " +
                             $"{nameof(groundLeyerMask)}. The player will never be grounded.", this);
        }

        // Same shape of silent failure, one step subtler: with this empty the player still moves
        // perfectly well, it just stops dead against every wall and crate instead of sliding.
        if (obstacleMask.value == 0)
        {
            Debug.LogWarning($"[{nameof(PlayerStateManager)}] '{name}' has an empty " +
                             $"{nameof(obstacleMask)}. The player will not slide along walls and " +
                             "props — it will stick to them. Run Tools > Nemesis > Repair Layer " +
                             "Masks, or set it to Ground + Wall + Props by hand.", this);
        }

        if (missing.Count == 0) return true;

        Debug.LogError($"[{nameof(PlayerStateManager)}] '{name}' could not resolve " +
                       $"{missing.Count} reference(s) from its own hierarchy: " +
                       $"{string.Join(", ", missing)}. The player has been disabled — assign them " +
                       $"in the inspector, or add the missing objects under the player.", this);
        return false;
    }

    private void OnDestroy()
    {
        PlayerRegistry.Unregister(this);

        // Safe even when Awake bailed out at ValidateReferences and never subscribed: '-=' on a
        // handler that was never added is a no-op.
        ModuleEvents.OnPenaltyApplied -= HandleModuleExploded;
        CaptureFadeView.OnCaptureRevealed -= HandleCaptureRevealed;
        NemesisEvents.OnCaptureResolved -= HandleCaptureResolved;

        // ModuleManager outlives the level: a player unloaded mid-capture must not leave the
        // module timer frozen for the next one.
        ReleaseCaptureTimerPause();
    }
    public override void Start()
    {
        base.Start();
        CatchUpModulePenalties();
    }

    /// <summary>
    /// Applies the penalty of every module that had already exploded before this player existed.
    /// ModuleManager outlives the level, the player does not: arriving at the next level (or at a
    /// level entered with a <see cref="LevelStartState"/>) would otherwise drop a limp the run
    /// earned. ApplyPenalty is idempotent, so a penalty that also arrives by event is harmless.
    /// </summary>
    private void CatchUpModulePenalties()
    {
        if (!ModuleManager.Exists) return;

        foreach (ModuleRuntime runtime in ModuleManager.Instance.GetAllModules())
        {
            if (runtime != null && runtime.Status == ModuleStatus.Exploded && runtime.Data != null)
                ApplyPenalty(runtime.Data.Penalty, runtime.Data);
        }
    }
    public override void Update()
    {
        // A lock whose owner was destroyed without giving it back (see SetLock).
        if (lockOwners.Count > 0 && lockOwners.RemoveWhere(IsDeadOwner) > 0 && !IsDisabled)
            holdsCrouchPose = false;

        TickStandUp();

        // Control is back after a capture: the module timer runs again from here.
        if (captureTimerPaused && !IsImmobilized) ReleaseCaptureTimerPause();
        if (recoveringFromCapture && !IsImmobilized) recoveringFromCapture = false;

        if (PauseManager.Exists && PauseManager.Instance.IsPaused) return;

        // During a scene change the level is already running behind the loading screen: keys
        // pressed there must not walk the player off before it is revealed. Same while lying on
        // the floor or getting up, while climbing into or out of a hiding spot, and while a scene
        // shot holds the player still.
        if (ScreenManager.IsInputLocked || IsStandingUp || hidingTransition || inputFrozen) inputDir = Vector3.zero;
        else InputUpdate();
        CheckGround();
        airborneTimer = isGrounded ? 0f : airborneTimer + Time.deltaTime;
        base.Update();
        UpdateLocomotionAnimSpeed();
        UpdateFalling();
    }

    /// <summary>
    /// Raises <c>isFalling</c> once the player has been dropping faster than
    /// <see cref="fallMinSpeed"/> for <see cref="fallDelay"/> with no floor within reach of the
    /// probe — the free fall into the bag pit at the start of Zona 2 — and clears it the frame the
    /// feet touch something. Never while carried by a platform, hidden, or held still (captured,
    /// standing up): those own the body and its animation.
    ///
    /// Landing <see cref="fallKnockdownHeight"/> or more below the last floor the feet stood on is
    /// a knockdown (<see cref="StartKnockdown"/>): the body hits the floor face down, lies there
    /// and gets up with the level-start stand-up.
    /// </summary>
    private void UpdateFalling()
    {
        if (!hasFallingParam) return;

        bool blocked = IsCarriedByPlatform || IsImmobilized || IsHidden || hidingTransition;
        bool falling = isFalling;

        if (blocked)
        {
            falling = false;
            fallTimer = 0f;
            if (!IsStandingUp) fallTopY = transform.position.y;
        }
        else if (isFalling)
        {
            if (feetOnGround)
            {
                falling = false;
                // Before isFalling clears, so the Animator takes the impact and not the landing.
                float drop = fallTopY - transform.position.y;
                PlayerEvents.Landed(this, drop);
                if (drop >= fallKnockdownHeight) StartKnockdown();
                fallTopY = transform.position.y;
            }
        }
        else if (feetOnGround)
        {
            fallTimer = 0f;
            fallTopY = transform.position.y;
        }
        else if (!isGrounded && rigBody.linearVelocity.y < -fallMinSpeed)
        {
            fallTimer += Time.deltaTime;
            falling = fallTimer >= fallDelay;
        }
        else
        {
            fallTimer = 0f;
        }

        if (falling == isFalling) return;
        isFalling = falling;
        fallTimer = 0f;
        animController.SetBool(FallingHash, isFalling);
    }

    // After the Animator: the stand-up clearance follows the blend it has just evaluated.
    private void LateUpdate() => UpdateModelHeight();

    /// <summary>
    /// Plays Walking / Running / Crouched Walking (and the injured clips standing in for them)
    /// at the rate the player is actually covering ground, relative to the speed that gait is
    /// meant to run at. Written after the state update, so it reads the velocity this frame's
    /// state just applied.
    ///
    /// This is what makes the footsteps follow the player's speed. The steps are AnimationEvents
    /// on the footfall frames, so they come exactly as fast as the legs do — and with the clips
    /// at a fixed rate the legs did not care how fast the player moved: accelerating out of idle,
    /// pressing into a wall, or sprinting with the chest penalty all walked at the clip's one
    /// cadence. Scaling playback by actual / nominal speed fixes the legs and the sound together.
    ///
    /// Nominal is the target speed of the current gait (legs and chest penalties included), so
    /// at a steady walk, run or limp the ratio is 1 and the clips look exactly as authored.
    /// </summary>
    private void UpdateLocomotionAnimSpeed()
    {
        if (!hasLocomotionSpeedParam) return;

        float target = 1f;
        float nominal = EffectiveMoveSpeed * speedMultiplier;
        if (nominal > 0.01f && isGrounded)
        {
            Vector3 v = rigBody.linearVelocity;
            v.y = 0f;
            target = Mathf.Clamp(v.magnitude / nominal, locomotionAnimSpeedRange.x, locomotionAnimSpeedRange.y);
        }

        // Smoothed: the Rigidbody's velocity jitters frame to frame against geometry, and the
        // cadence should not.
        float k = 1f - Mathf.Exp(-locomotionAnimSpeedSharpness * Time.deltaTime);
        locomotionAnimSpeed = Mathf.Lerp(locomotionAnimSpeed, target, k);
        animController.SetFloat(LocomotionSpeedHash, locomotionAnimSpeed);
    }

    private bool HasAnimatorParameter(string paramName, AnimatorControllerParameterType type)
    {
        if (animController == null || animController.runtimeAnimatorController == null) return false;
        foreach (AnimatorControllerParameter p in animController.parameters)
            if (p.name == paramName && p.type == type) return true;

        Debug.LogWarning($"[Player] The Animator has no {type} parameter '{paramName}', so the " +
                         "walk/run clips play at a fixed rate whatever the player's speed.", this);
        return false;
    }
    private void InitializeStates()
    {
        States.Add(EPlayerState.Idle, new PlayerIdleState(EPlayerState.Idle, this));
        States.Add(EPlayerState.Moving, new PlayerMovingState(EPlayerState.Moving, this));
        States.Add(EPlayerState.Crouch, new PlayerCrouchState(EPlayerState.Crouch, this));
        States.Add(EPlayerState.Interacting, new PlayerBoxInteractingState(EPlayerState.Interacting, this));
        States.Add(EPlayerState.Hidden, new PlayerHiddenState(EPlayerState.Hidden, this));
        States.Add(EPlayerState.Disabled, new PlayerDisabledState(EPlayerState.Disabled, this));
        CurrentState = States[EPlayerState.Idle];
    }
    private void InputUpdate()
    {
        // Get the forward vector based on where the camera is looking
        orientation.forward = (transform.position - new Vector3(cameraTransform.position.x, transform.position.y, cameraTransform.position.z)).normalized;

        // Build the movement direction vector from the inputs.
        //
        // Player/Move, unsmoothed on purpose. The old smoothed legacy axes kept reporting a value
        // for a third of a second after the key was released, and for that whole time
        // PlayerMovingState kept driving the character at FULL speed ("he keeps walking after I
        // let go"). The ramp UP is owned by SO_Movement.Acceleration in PlayerMovingState, where
        // it can be tuned and where it applies to gamepads too.
        Vector2 move = GameInput.MoveValue;
        inputDir = orientation.forward * move.y
                 + orientation.right   * move.x;
        inputDir.Normalize();
        inputDir = HoldBackIntoReleasedBox(move, inputDir);

        // Crouch mechanic. Standing back up is gated on headroom: pressing crouch under a low
        // ceiling must NOT grow the capsule into it — that wedges the Rigidbody between the floor
        // and the slab and the player freezes in place (the reported bug). The request is
        // remembered instead and honoured automatically as soon as the space above clears.
        // Not under a menu: on a gamepad B is both Crouch and UI/Exit, and closing the inventory
        // must not crouch the player too.
        // Hold mode (Settings > Controls): the press crouches and the release asks to stand, through
        // the same headroom latch as the toggle. Edges only, never the held state, so a crouch some
        // other system set (a box released, a capture) is not undone by a key that is not down.
        // Not with a box in hand either: there is no crouched push, and the flag alone would drop the
        // camera and shorten the Nemesis's sight while the character stays standing.
        bool crouchInputAllowed = !PauseManager.IsGameplayInputBlocked && !isInteracting;
        if (!GameInput.CrouchToggleMode && crouchInputAllowed)
        {
            if (GameInput.CrouchPressed)
            {
                isCrouch = true;
                wantsToStand = false;
            }
            else if (GameInput.CrouchReleased && isCrouch)
            {
                if (HasHeadroomToStand()) isCrouch = false;
                else wantsToStand = true;
            }
        }
        else if (GameInput.CrouchPressed && crouchInputAllowed)
        {
            if (!isCrouch)
            {
                isCrouch = true;
                wantsToStand = false;
            }
            else if (wantsToStand)
            {
                wantsToStand = false;   // second press: drop the pending stand-up, stay crouched.
            }
            else if (HasHeadroomToStand())
            {
                isCrouch = false;
            }
            else
            {
                wantsToStand = true;
            }
        }

        // Deferred stand-up: the player asked to stand while blocked and has now moved clear.
        if (isCrouch && wantsToStand && HasHeadroomToStand())
        {
            isCrouch = false;
            wantsToStand = false;
        }

        // R is gone. It was the stand-in for a hiding spot while the system did not exist, and
        // HidingSpot has replaced it. The F10 console keeps a Hide toggle (DebugHidden) for
        // exercising the Nemesis's vision in a scene with no spot built into it.
    }
    /// <summary>How far above the pivot the ground probe starts. High enough to clear a step the
    /// player is already standing on, low enough to stay inside the capsule.</summary>
    private const float GroundProbeStart = 1f;

    /// <summary>Length of the ground probe. It used to be unbounded, which is how a ray that
    /// missed the floor entirely still came back with a usable-looking normal.</summary>
    private const float GroundProbeLength = 2f;

    /// <summary>
    /// Below this angle the ground counts as flat and gravity stays on.
    ///
    /// It was 1 degree, and that is most of why walking into anything got you stuck: every bevel,
    /// every slightly-off prop face clears one degree, so the probe would read a crate as a slope,
    /// switch gravity OFF, and project the movement up along its face. The player climbed the
    /// prop and stayed there.
    /// </summary>
    private const float FlatGroundAngle = 5f;

    private void CheckGround()
    {
        // Masked, bounded, and its return value actually checked. All three were missing: the old
        // probe was Physics.Raycast(pos + up, down, out hit) with no mask and no distance, so it
        // reported the normal of whatever it happened to hit first — a prop, a decorative shell,
        // geometry on the far side of the level — and THAT normal is what moveDir gets projected
        // onto below. A miss was worse still: hitRay stays default, normal is Vector3.zero, and
        // Vector3.Angle(zero, up) is 0, so a probe that hit nothing read as perfectly flat floor.
        bool hitGround = Physics.Raycast(transform.position + Vector3.up * GroundProbeStart,
                                         Vector3.down, out RaycastHit hitRay, GroundProbeLength,
                                         groundLeyerMask, QueryTriggerInteraction.Ignore);

        if (!hitGround)
        {
            // The probe can miss while the player is still standing on something — on the lip of a
            // step, the ray leaves from just inside the edge. The sphere answers "am I on ground"
            // where the ray answers "what is its normal", and only the second one is unavailable
            // here, so movement falls back to the raw input direction.
            // Being carried is the third answer, and it outranks both probes: the cabin of a
            // moving platform is solid floor the player is demonstrably standing on, it is just
            // not on a layer either of them is allowed to see. See the carrier field.
            bool onGroundLayer = IsCarriedByPlatform
                              || Physics.CheckSphere(transform.position, capsuleColl.radius, groundLeyerMask,
                                                     QueryTriggerInteraction.Ignore);
            if (onGroundLayer) heldSupportTimer = 0f;
            // Ground the probes cannot see at all: a prop or a wall top the player fell onto, more
            // than a metre above any floor (the barrels under the Zona 1 plank walkway).
            isGrounded = onGroundLayer || IsSupportedBelow();
            // The sphere sits at the feet, so when it touches the feet are on something.
            feetOnGround = isGrounded;
            rigBody.useGravity = true;
            moveDir = inputDir;
            return;
        }

        float groundAngle = Vector3.Angle(hitRay.normal, Vector3.up);

        if (groundAngle >= groundAngleLimit)
        {
            // Aboard a cabin the probe can still find something too steep to stand on -- the shaft
            // wall sliding past, the lip of the landing below. The floor under the player's feet is
            // the cabin either way, so the verdict stays "grounded".
            // The ray only reports the face right under the centre. The capsule can be resting on
            // walkable ground with that face beside it (the end face of a pallet ramp at its top), or
            // sitting still on something round (a barrel's rim): see IsSupportedBelow.
            isGrounded = IsCarriedByPlatform || IsSupportedBelow();
            // Landing on something too steep to stand on still ends a fall: the feet are on it.
            feetOnGround = isGrounded || !IsAboveGround(hitRay, groundAngle);
            rigBody.useGravity = true;
            moveDir = inputDir;
            return;
        }

        isGrounded = true;
        heldSupportTimer = 0f;
        feetOnGround = !IsAboveGround(hitRay, groundAngle);

        // The probe reaches a metre below the feet, so "it found walkable ground" is not "the feet
        // are on it". In the air above a ramp the slope-following below would glide the player down
        // the ramp's angle with gravity off instead of letting them drop onto it.
        if (!feetOnGround)
        {
            rigBody.useGravity = true;
            moveDir = inputDir;
            return;
        }

        // Gravity off is how the player sticks to a ramp instead of bouncing down it — but only on
        // a real ramp. See FlatGroundAngle.
        rigBody.useGravity = groundAngle <= FlatGroundAngle;

        // Slope-following without slowing down. This was ProjectOnPlane(inputDir, normal), and
        // projecting a unit horizontal vector onto a tilted plane shortens it to cos(angle): the
        // horizontal speed came out at cos^2 — about 79% on the 27 degree stair ramp — and because
        // UpdateLocomotionAnimSpeed scales the legs by actual/nominal speed, the walk cycle
        // slowed down with it.
        //
        // The horizontal part is kept exactly as the input gave it and only the vertical term is
        // solved for, so the result still lies in the ground plane (dot with the normal is zero)
        // and a stair costs the same pace as a flat corridor. Speed ALONG the slope is therefore
        // 1/cos(angle) of the walking speed, which is what stops a stair from feeling like wading.
        Vector3 normal = hitRay.normal;
        float rise = -(normal.x * inputDir.x + normal.z * inputDir.z) / Mathf.Max(normal.y, 0.1f);
        moveDir = new Vector3(inputDir.x, rise, inputDir.z);
        slopeNormal = normal;
    }

    /// <summary>
    /// How far above the surface under it the capsule may hover and still count as standing on it,
    /// on top of the lift its rounded bottom gets on a slope.
    /// </summary>
    private const float AirborneGap = 0.15f;

    /// <summary>
    /// True when the capsule is clearly in the air over the ground the probe found. On a slope the
    /// bottom hemisphere rests r / cos(angle) above the surface straight under its centre, not r,
    /// so that is the baseline the gap is measured from. Never while a platform carries the player:
    /// the cabin owns the vertical there.
    /// </summary>
    private bool IsAboveGround(RaycastHit hit, float groundAngle)
    {
        if (IsCarriedByPlatform || capsuleColl == null) return false;

        float radius = capsuleColl.radius;
        float sphereCentreY = transform.TransformPoint(capsuleColl.center).y
                            - Mathf.Max(0f, capsuleColl.height * 0.5f - radius);
        float restHeight = radius / Mathf.Max(Mathf.Cos(groundAngle * Mathf.Deg2Rad), 0.1f);

        return sphereCentreY - hit.point.y > restHeight + AirborneGap;
    }

    /// <summary>How far above the bottom hemisphere's centre the support cast starts, and how far
    /// below that centre it reaches: a few centimetres under the feet.</summary>
    private const float SupportCastLift = 0.1f;
    private const float SupportCastReach = 0.1f;

    /// <summary>The support cast is this much thinner than the capsule, so a wall the capsule is
    /// brushing against (it touches the side, not the bottom) is never taken for a floor.</summary>
    private const float SupportCastSkin = 0.02f;

    /// <summary>Falling faster than this is falling, whatever the cast finds below.</summary>
    private const float SupportMaxFallSpeed = 0.5f;

    /// <summary>Moving slower than this, under gravity, counts as held up by something.</summary>
    private const float SupportStillSpeed = 0.1f;

    /// <summary>
    /// True when something solid is holding the player up that the ground probe missed or read as
    /// too steep: the fallback CheckGround uses before declaring the player airborne.
    ///
    /// The probe is one ray down the middle and trusts the normal of the first Default/Ground face
    /// it meets. Two ways that was wrong, both measured with the real controller on the real level
    /// (2026-12-10):
    /// - At the top of the Zona 2 pallet ramps the ray lands on the pallet's 70 degree end face while
    ///   the capsule is still on its top. One frame of "airborne" sent Moving to Idle, which zeroes
    ///   CurrentVelocity and the horizontal speed: the player stopped dead mid-climb and had to
    ///   accelerate again from nothing.
    /// - Falling off the Zona 1 plank walkway onto the barrels or the fallen beam under it, the body
    ///   came to rest on a rim the ray read at 45-64 degrees, on a prop too high for the ray to reach
    ///   the floor, or hanging on the beam by the side of the capsule. Airborne forever: Moving
    ///   refuses to move while airborne, so no key did anything — a soft lock. About 2 % of the
    ///   simulated falls across both zones ended like that.
    ///
    /// Two answers, in order:
    /// 1. Walkable ground right under the feet counts at once. A sphere a hair thinner than the
    ///    capsule is swept a few centimetres down from its bottom hemisphere, against everything the
    ///    capsule collides with (Props, Wall and the Ignore Raycast rails too, not only the ground
    ///    mask).
    /// 2. Anything else counts once the body has been held for <see cref="heldSupportSeconds"/>: the
    ///    cast found something steep under it, or it has stopped moving. Gravity is on in both
    ///    branches that call this, so a body that stays still is resting on something, whatever the
    ///    probes make of it; a real fall or slide is not still and soon falls faster than
    ///    <see cref="SupportMaxFallSpeed"/>. Once held it stays held until the body really falls, so
    ///    walking along whatever holds it does not flicker back to "airborne" every step.
    ///
    /// Gravity stays on and movement stays flat while this is what holds the player up, so it never
    /// lets anyone climb: it only gives back control on whatever they are already standing on.
    /// </summary>
    private bool IsSupportedBelow()
    {
        if (capsuleColl == null || rigBody == null || rigBody.isKinematic)
        {
            heldSupportTimer = 0f;
            return false;
        }

        Vector3 velocity = rigBody.linearVelocity;
        if (velocity.y < -SupportMaxFallSpeed)
        {
            heldSupportTimer = 0f;
            return false;
        }

        float radius = capsuleColl.radius;
        Vector3 centre = transform.TransformPoint(capsuleColl.center);
        Vector3 bottomCentre = centre - Vector3.up * Mathf.Max(0f, capsuleColl.height * 0.5f - radius);
        bool hitBelow = Physics.SphereCast(bottomCentre + Vector3.up * SupportCastLift,
                                           Mathf.Max(0.01f, radius - SupportCastSkin), Vector3.down,
                                           out RaycastHit hit, SupportCastLift + SupportCastReach,
                                           groundLeyerMask.value | obstacleMask.value,
                                           QueryTriggerInteraction.Ignore);

        if (hitBelow && Vector3.Angle(hit.normal, Vector3.up) < groundAngleLimit)
        {
            heldSupportTimer = 0f;
            return true;
        }

        if (heldSupportTimer < heldSupportSeconds)
        {
            bool held = hitBelow || velocity.sqrMagnitude < SupportStillSpeed * SupportStillSpeed;
            heldSupportTimer = held ? heldSupportTimer + Time.deltaTime : 0f;
        }
        return heldSupportTimer >= heldSupportSeconds;
    }

    /// <summary>
    /// The vertical speed the movement writes. Moving and Crouch rewrite the velocity every frame,
    /// and handing back desired.y (zero on flat ground) erased the one physics step of gravity the
    /// body had built since: a player running off a pallet or a ledge drifted out level, a metre
    /// up if need be, until the keys were released — the probe still found floor below, so the
    /// Moving state never dropped to Idle. With gravity on, a fall already under way is now kept;
    /// upward speed is still capped at desired.y exactly as before, so cresting a ramp launches
    /// nobody. With gravity off (on a ramp) the slope term is the whole answer, and aboard a lift
    /// the cabin owns the vertical.
    /// </summary>
    private float MoveVerticalSpeed(float desiredY) =>
        rigBody.useGravity && !IsCarriedByPlatform
            ? Mathf.Min(desiredY, rigBody.linearVelocity.y)
            : desiredY;

    /// <summary>Margin the stand-up probe is shrunk by so brushing a wall does not read as a ceiling.</summary>
    private const float StandCheckSkin = 0.05f;

    /// <summary>standBlockMask if the designer set it, otherwise Ground + Wall + Props.</summary>
    private int ResolvedStandBlockMask =>
        standBlockMask.value != 0 ? standBlockMask.value : (groundLeyerMask.value | obstacleMask.value);

    /// <summary>
    /// True when a standing-height capsule would fit where the player is right now.
    ///
    /// Sweeps a sphere the player's width straight up, from the crouched head to where the
    /// standing head would be — so it never touches the floor and never self-hits (the player is
    /// not in <see cref="ResolvedStandBlockMask"/>). Gates the crouch->stand transition; see
    /// InputUpdate. Returns true if the collider or SO is missing rather than trapping the player.
    /// </summary>
    public bool HasHeadroomToStand()
    {
        if (capsuleColl == null || movement == null) return true;

        float currentHeight = capsuleColl.height;
        float targetHeight = movement.StandingHeight;
        if (targetHeight <= currentHeight) return true;

        float radius = Mathf.Max(0.01f, capsuleColl.radius - StandCheckSkin);
        Vector3 origin = transform.position + Vector3.up * (currentHeight - radius);
        float distance = targetHeight - currentHeight;

        return !Physics.SphereCast(origin, radius, Vector3.up, out _, distance,
                                   ResolvedStandBlockMask, QueryTriggerInteraction.Ignore);
    }

    /// <summary>
    /// Locks the player like <c>IsDisabled = true</c>, except that a player crouched under a ceiling
    /// too low to stand under stays crouched for the length of the lock.
    ///
    /// A plain lock sends the FSM through Disabled, and the way out of Crouch stands the capsule back
    /// up (PlayerCrouchState.ExitState). With a slab right above the head that puts the capsule inside
    /// it, and the solver pushes the player through the level — which is what a module exploding in a
    /// crawl space did. Here the FSM stays in Crouch, frozen (it reads <see cref="HoldsCrouchPose"/>),
    /// and control comes back still crouched when the lock is released.
    ///
    /// Decided once, as the lock starts. With room to stand there is nothing to hold and this is
    /// exactly <c>IsDisabled = true</c>. A player somebody else already locked is left alone, so the
    /// hold can never ride on a capture's lock. Released the usual way, <c>IsDisabled = false</c>,
    /// which drops the hold with it.
    /// </summary>
    public void DisableKeepingCrouch()
    {
        if (IsDisabled) return;

        holdsCrouchPose = isCrouch && !HasHeadroomToStand();
        isDisabled = true;
    }

    /// <summary>
    /// The same, as <paramref name="owner"/>'s lock (<see cref="SetLock"/>): released with
    /// <c>SetLock(owner, false)</c>, and by nobody else. Taken even when the player is already locked
    /// (a capture lying on the floor), so the owner's shot keeps the player still for its whole length
    /// whatever releases the other lock meanwhile; the crouch is only held when this lock is the one
    /// that stops a free player, as above.
    /// </summary>
    public void DisableKeepingCrouch(object owner)
    {
        if (owner == null) return;

        if (!IsDisabled) holdsCrouchPose = isCrouch && !HasHeadroomToStand();
        lockOwners.Add(owner);
    }

    /// <summary>
    /// Writes the movement velocity onto the Rigidbody, deflected along anything solid it is about
    /// to run into.
    ///
    /// The states used to assign <c>linearVelocity = MoveDir * CurrentVelocity</c> directly, and
    /// that is the whole of "you get stuck on every prop". The solver resolves the collision and
    /// zeroes the component going into the obstacle; the next frame this assignment puts the full
    /// vector back, pointing into it again. Nothing ever slides — you press forward against a
    /// crate and stop dead, at any angle, which is not how a wall is supposed to feel.
    ///
    /// Only the horizontal part is deflected. The vertical component is the slope-following term
    /// CheckGround produced, and projecting that away would stop the player walking up ramps.
    ///
    /// Takes the whole vector rather than a speed because the two callers do not agree on the
    /// direction: Moving steers by <see cref="MoveDir"/> (input, projected onto the ground normal)
    /// and Crouch by the body's own facing. That difference is theirs to keep; only the deflection
    /// is shared.
    /// </summary>
    public void ApplyMoveVelocity(Vector3 desired)
    {
        Vector3 horizontal = new Vector3(desired.x, 0f, desired.z);

        float horizontalSpeed = horizontal.magnitude;
        if (horizontalSpeed < 0.01f || obstacleMask.value == 0)
        {
            // Stopping ends a step climb: nobody keeps rising onto a pallet they stopped walking at.
            stepTopY = float.NegativeInfinity;
            rigBody.linearVelocity = new Vector3(desired.x, MoveVerticalSpeed(desired.y), desired.z);
            return;
        }

        GetCapsuleProbe(out Vector3 bottom, out Vector3 top, out float radius);

        // One physics step of travel plus the skin: far enough to see the wall before touching it,
        // short enough that it does not deflect around something two metres away.
        //
        // Floored, because the speed-derived part collapses at walking pace — crouching at
        // 1.5 m/s gives 3 cm of lookahead, which only ever fires on the frame the capsule is
        // already against the wall, and deflecting one frame late is what a stutter feels like.
        float probeDistance = Mathf.Max(MinObstacleProbe,
                                        horizontalSpeed * Time.fixedDeltaTime + ObstacleSkin);

        // Two passes, for corners. One deflection slides along a single wall fine, but in a corner
        // (two walls, or a crate against a wall) the slide along the first runs straight into the
        // second: the solver stops it there, and the next step deflects off the first wall again,
        // so the player shivered in the corner instead of stopping or sliding out of it.
        Vector3 slide = horizontal;
        Vector3 firstNormal = Vector3.zero;

        for (int pass = 0; pass < SlidePasses; pass++)
        {
            float slideSpeed = slide.magnitude;
            if (slideSpeed < 0.01f) break;

            if (!TryGetObstacleNormal(bottom, top, radius, slide / slideSpeed, probeDistance,
                                      out Vector3 normal, out RaycastHit obstacle))
                break;

            // A low ledge with floor on top is walked up onto, not slid along. See TryStepUp.
            if (TryStepUp(obstacle, slide / slideSpeed)) break;

            slide = Vector3.ProjectOnPlane(slide, normal);

            if (pass == 0)
            {
                firstNormal = normal;
                continue;
            }

            // Sliding off the second wall points back into the first: pinned in the corner.
            // Standing still is the honest answer, and it is what ends the shiver.
            if (Vector3.Dot(slide, firstNormal) < -0.001f) slide = Vector3.zero;
        }

        // On a ramp the slope term was solved for the input direction. Deflected, the body moves
        // along the slide instead, and keeping the old term made it climb faster than the ramp
        // rises: it peeled off the surface, read as airborne at the crest and was launched over it.
        // Solved again for the slide, it stays on the ramp.
        float desiredY = desired.y;
        if (!rigBody.useGravity && !IsCarriedByPlatform && desiredY != 0f &&
            (slide - horizontal).sqrMagnitude > 0.0001f)
        {
            desiredY = -(slopeNormal.x * slide.x + slopeNormal.z * slide.z) / Mathf.Max(slopeNormal.y, 0.1f);
        }

        float verticalSpeed = MoveVerticalSpeed(desiredY);
        if (IsClimbingStep)
        {
            // As fast as the walk (a 45 degree climb), but never more than what is left to the top
            // in one physics step, so the feet land on it instead of hopping past.
            float toTop = (stepTopY - FeetY) / Mathf.Max(Time.fixedDeltaTime, 0.001f);
            float climb = Mathf.Min(Mathf.Max(horizontalSpeed, StepMinClimbSpeed), toTop);
            verticalSpeed = Mathf.Max(verticalSpeed, climb);
        }

        rigBody.linearVelocity = new Vector3(slide.x, verticalSpeed, slide.z);
    }

    /// <summary>How far past the edge the step's top is looked for, and how far the capsule is
    /// checked for room up there.</summary>
    private const float StepInset = 0.1f;

    /// <summary>Lower than this is not a step: the capsule's rounded bottom rolls over it alone.</summary>
    private const float StepMinHeight = 0.02f;

    /// <summary>The climb aims this far above the step's top, so the feet clear its edge.</summary>
    private const float StepClearance = 0.02f;

    /// <summary>Slowest the body rises while climbing a step, for crouched or slow walking.</summary>
    private const float StepMinClimbSpeed = 1.5f;

    /// <summary>A climb that has not reached the top in this long is abandoned.</summary>
    private const float StepMaxClimbSeconds = 0.5f;

    private float FeetY => transform.TransformPoint(capsuleColl.center).y - capsuleColl.height * 0.5f;

    /// <summary>Rising onto a step TryStepUp accepted, and not there yet.</summary>
    private bool IsClimbingStep =>
        FeetY < stepTopY && Time.time - stepStartTime < StepMaxClimbSeconds;

    /// <summary>
    /// True when what the obstacle cast hit is a ledge the player can walk up onto, and starts the
    /// climb: ApplyMoveVelocity then keeps the speed instead of deflecting it, and lifts the body
    /// until the feet clear the top.
    ///
    /// This is a Rigidbody, not a CharacterController, so there is no step offset. The cast meets
    /// the top edge of anything a few centimetres tall at 60 degrees or more, steeper than
    /// groundAngleLimit, so it deflected like a wall: head-on the player ran on the spot against a
    /// pallet 18 cm high (the two by the Zona 2 exit, measured 2026-12-10: 180 approaches out of
    /// 180 never got on), and at an angle it slid along its edge losing speed.
    ///
    /// A ledge counts when all of these hold:
    /// - the player is on level ground (gravity on) and not falling. From a ramp the body is
    ///   already rising, and a step from there lands on whatever runs beside the ramp: the
    ///   dumpster rim next to the DISTRIBUIDOR_N pallet ramps;
    /// - the edge is at most <see cref="maxStepHeight"/> above the feet. A wall is met at the cast's
    ///   own centre height, above that, so walls never count;
    /// - just past the edge there is walkable ground (groundLeyerMask), at most maxStepHeight up.
    ///   That mask includes Default, where most props are, so what stops a crate or a cabinet
    ///   being climbed is its height, not its layer;
    /// - the capsule fits standing up there.
    /// </summary>
    private bool TryStepUp(RaycastHit obstacle, Vector3 direction)
    {
        if (maxStepHeight <= 0f || !isGrounded || !rigBody.useGravity
            || rigBody.linearVelocity.y < -SupportMaxFallSpeed) return false;

        float feetY = FeetY;
        if (obstacle.point.y - feetY > maxStepHeight) return false;

        Vector3 from = obstacle.point + direction * StepInset;
        from.y = feetY + maxStepHeight + SupportCastLift;
        if (!Physics.Raycast(from, Vector3.down, out RaycastHit topHit, maxStepHeight + SupportCastLift,
                             groundLeyerMask, QueryTriggerInteraction.Ignore))
            return false;
        if (Vector3.Angle(topHit.normal, Vector3.up) >= groundAngleLimit) return false;

        float height = topHit.point.y - feetY;
        if (height < StepMinHeight || height > maxStepHeight) return false;

        GetCapsuleProbe(out Vector3 bottom, out Vector3 top, out float radius);
        Vector3 lift = Vector3.up * (height + StepClearance) + direction * StepInset;
        if (Physics.CheckCapsule(bottom + lift, top + lift, radius, groundLeyerMask | obstacleMask,
                                 QueryTriggerInteraction.Ignore))
            return false;

        if (!IsClimbingStep) stepStartTime = Time.time;
        stepTopY = topHit.point.y + StepClearance;
        return true;
    }

    /// <summary>How many surfaces one step may slide off. Two covers a corner; a third wall in the
    /// same step is a dead end the solver handles on its own.</summary>
    private const int SlidePasses = 2;

    /// <summary>
    /// The horizontal normal of the first obstacle a capsule cast along <paramref name="direction"/>
    /// meets. False when nothing is in the way, and also when all it meets is floor or ceiling:
    /// deflecting along a vertical normal would cancel the movement instead of redirecting it.
    ///
    /// A walkable ramp is floor too. obstacleMask includes Ground, and on any slope steeper than
    /// about 20 degrees the cast meets the ramp itself a few centimetres ahead: its tilted normal
    /// still has a horizontal part, and deflecting along it cancelled the uphill movement, so the
    /// player stood at the foot of every stair ramp unable to climb it.
    /// </summary>
    private bool TryGetObstacleNormal(Vector3 bottom, Vector3 top, float radius, Vector3 direction,
                                      float distance, out Vector3 normal, out RaycastHit hit)
    {
        normal = Vector3.zero;

        if (!Physics.CapsuleCast(bottom, top, radius, direction, out hit, distance,
                                 obstacleMask, QueryTriggerInteraction.Ignore))
            return false;

        if (IsWalkableGround(hit)) return false;

        normal = new Vector3(hit.normal.x, 0f, hit.normal.z);
        if (normal.sqrMagnitude <= 0.0001f) return false;

        normal.Normalize();
        return true;
    }

    /// <summary>Ground the player could stand on: a surface the ground probe sees, no steeper than
    /// CheckGround accepts. Props and walls are not on the ground mask, so they still deflect.</summary>
    private bool IsWalkableGround(RaycastHit hit) =>
        (groundLeyerMask.value & (1 << hit.collider.gameObject.layer)) != 0 &&
        Vector3.Angle(hit.normal, Vector3.up) < groundAngleLimit;

    /// <summary>Margin the obstacle cast is shrunk by, so a capsule already resting against a wall
    /// does not report a zero-distance hit every frame and jitter.</summary>
    private const float ObstacleSkin = 0.05f;

    /// <summary>Shortest the obstacle lookahead is allowed to get, whatever the speed.</summary>
    private const float MinObstacleProbe = 0.15f;

    /// <summary>
    /// The two hemisphere centres and the radius of the capsule in world space, shrunk by
    /// <see cref="ObstacleSkin"/>. Read off the collider rather than from SO_Movement because the
    /// crouch state rewrites the collider at runtime and the SO does not follow.
    /// </summary>
    private void GetCapsuleProbe(out Vector3 bottom, out Vector3 top, out float radius)
    {
        radius = Mathf.Max(0.01f, capsuleColl.radius - ObstacleSkin);

        Vector3 centre = transform.TransformPoint(capsuleColl.center);
        float halfSpine = Mathf.Max(0f, capsuleColl.height * 0.5f - capsuleColl.radius);

        bottom = centre - Vector3.up * halfSpine;
        top = centre + Vector3.up * halfSpine;
    }
    public void SetPlayerPositionAndDirection(Vector3 newPosition, Vector3 newForward)
    {
        nextPosition = new Vector3(newPosition.x, transform.position.y, newPosition.z);
        nextDirection = newForward;
    }
    /// <summary>
    /// Hard-moves the player and cancels any physics momentum.
    ///
    /// Not the same as <see cref="SetPlayerPositionAndDirection"/>, which only queues a target
    /// for the interpolated approach that PlayerBoxInteractingState drives. A checkpoint respawn
    /// has to land instantly and drop the velocity, otherwise the player keeps sliding at the
    /// speed it was running at when the Nemesis grabbed it.
    /// </summary>
    public void TeleportTo(Vector3 position, Quaternion rotation)
    {
        if (rigBody != null)
        {
            rigBody.linearVelocity = Vector3.zero;
            rigBody.angularVelocity = Vector3.zero;
        }

        transform.SetPositionAndRotation(position, rotation);

        Vector3 forward = rotation * Vector3.forward;
        if (playerBody != null) playerBody.forward = forward;

        // The queued target is overwritten too: a state caught mid-interpolation would otherwise
        // drag the player straight back to where it was captured.
        nextPosition = position;
        nextDirection = forward;

        // The colliders still sit at the old position until the next physics step. Without this
        // the ground check on the respawn frame reads the geometry the player came from.
        Physics.SyncTransforms();
    }

    /// <summary>
    /// The Nemesis grabbed the player. Per spec this is the ONLY thing the Nemesis is allowed to
    /// call directly — it must not reach into save/UI itself. Everything that happens next
    /// (checkpoint respawn, or the hard defeat fallback) reacts to PlayerEvents.OnPlayerCaptured
    /// instead of being invoked from here. With no CheckpointManager in the scene at all,
    /// <see cref="CaptureDefeatFallback"/> reports the defeat, so the grab never freezes the game.
    ///
    /// Ignored while the player is locked by anything, an owner's lock included (a shot owns them).
    /// </summary>
    public void OnCaptured()
    {
        if (IsDisabled) return;

        // Caught again while still getting up: the new capture owns the player from here.
        EndStandUp();

        // The seconds spent grabbed, on the black screen and getting up are not the player's to
        // lose: the active module's timer stops until control comes back (see Update). The
        // capture penalty itself is still applied at the respawn, by CheckpointManager.
        if (!captureTimerPaused && ModuleManager.Exists)
        {
            ModuleManager.Instance.PauseTicking();
            captureTimerPaused = true;
        }

        isDisabled = true;
        recoveringFromCapture = true;
        PlayerEvents.PlayerCaptured(this);
    }

    private void ReleaseCaptureTimerPause()
    {
        if (!captureTimerPaused) return;
        captureTimerPaused = false;
        if (ModuleManager.Exists) ModuleManager.Instance.ResumeTicking();
    }

    /// <summary>
    /// Takes back a capture that ended the run (the defeat screen) without a respawn: the player
    /// is free and out of the capture span, as if the grab had not happened. The caller places them.
    /// A respawn does this through <see cref="CheckpointManager"/>; a capture with no respawn never
    /// gets there, and the player is left disabled for good.
    /// </summary>
    public void RecoverFromDefeat()
    {
        EndStandUp();
        recoveringFromCapture = false;
        IsDisabled = false;
        ReleaseCaptureTimerPause();
    }

    // ── Stand-up ────────────────────────────────────────────────────────────────

    /// <summary>
    /// Puts the player on the first frame of the stand-up clip — lying on the floor — and locks it
    /// there until <see cref="PlayStandUp"/>. Call it while the screen is still black.
    /// </summary>
    /// <returns>False when the controller has no state for this stand-up (setup tool not run):
    /// the player is then left exactly as it was, unlocked.</returns>
    public bool HoldLyingPose(EStandUp kind)
    {
        if (kind == EStandUp.Init && !PlaysInitStandUpHere()) return false;
        if (!TryGetStandUpState(kind, out int hash)) return false;

        standUpKind = kind;
        standUpStateHash = hash;
        standUpPhase = EStandUpPhase.Lying;
        standUpElapsed = 0f;
        StandUpProgress = 0f;
        captureFallbackAt = -1f;

        // Gets up standing, whatever stance the player was caught in.
        isCrouch = false;
        wantsToStand = false;
        inputDir = Vector3.zero;
        currentVelocity = 0f;
        if (rigBody != null)
        {
            rigBody.linearVelocity = Vector3.zero;
            rigBody.angularVelocity = Vector3.zero;
        }

        animController.Play(standUpStateHash, 0, 0f);
        return true;
    }

    /// <summary>
    /// Plays the stand-up from its first frame. Control comes back on its last frame. Lies the
    /// player down first if <see cref="HoldLyingPose"/> was not called; a stand-up of the same kind
    /// already playing is left alone.
    /// </summary>
    public void PlayStandUp(EStandUp kind)
    {
        if (standUpPhase == EStandUpPhase.Playing && standUpKind == kind) return;
        if ((standUpPhase == EStandUpPhase.None || standUpKind != kind) && !HoldLyingPose(kind)) return;

        // The cinematic can start the clip on the very frame the camera locks: without this, the
        // lock pick-up in TickStandUp would run after it and lie the player back down on frame 0.
        if (kind == EStandUp.Init) initStandUpHandled = true;

        bool fromFloor = standUpPhase == EStandUpPhase.Knocked;

        standUpPhase = EStandUpPhase.Playing;
        standUpElapsed = 0f;
        standUpClipSeconds = 0f;
        StandUpSecondsLeft = 0f;
        captureFallbackAt = -1f;

        if (kind == EStandUp.AfterFall) animController.SetFloat(FallStandUpSpeedHash, FallStandUpSpeed());

        // After a knockdown the body is already lying in the clip's first pose (the impact ends on
        // it), so it blends in instead of snapping.
        if (fromFloor && fallStandUpBlend > 0f)
            animController.CrossFadeInFixedTime(standUpStateHash, fallStandUpBlend, 0, 0f);
        else
            animController.Play(standUpStateHash, 0, 0f);
    }

    /// <summary>
    /// The player has just landed from a high fall: the Animator takes the impact (isKnockedDown),
    /// and the player stays on the floor, immobilized, for <see cref="fallLyingSeconds"/> before
    /// getting up with the level-start stand-up. Lands on its feet instead when the controller has
    /// no impact or stand-up to play.
    /// </summary>
    private void StartKnockdown()
    {
        if (!hasKnockedDownParam || !TryGetStandUpState(EStandUp.AfterFall, out int hash)) return;

        // Only the Falling state leads into the impact. A fall that never got there (crouched or
        // pushing: those states have no way into it) lands on its feet, instead of lying frozen in
        // that pose and then snapping face down into the stand-up.
        if (!IsInFallingState()) return;

        standUpKind = EStandUp.AfterFall;
        standUpStateHash = hash;
        standUpPhase = EStandUpPhase.Knocked;
        standUpElapsed = 0f;
        StandUpProgress = 0f;
        StandUpSecondsLeft = 0f;
        captureFallbackAt = -1f;

        isCrouch = false;
        wantsToStand = false;
        inputDir = Vector3.zero;
        currentVelocity = 0f;
        if (rigBody != null)
        {
            rigBody.linearVelocity = Vector3.zero;
            rigBody.angularVelocity = Vector3.zero;
        }

        SetKnockedDown(true);
    }

    /// <summary>Layer 0 is in the Falling state, or blending into it.</summary>
    private bool IsInFallingState()
    {
        if (animController == null) return false;
        if (animController.GetCurrentAnimatorStateInfo(0).shortNameHash == FallingStateHash) return true;
        return animController.IsInTransition(0) &&
               animController.GetNextAnimatorStateInfo(0).shortNameHash == FallingStateHash;
    }

    /// <summary>
    /// Fall Stand Up's speed multiplier so the clip lasts <see cref="fallStandUpSeconds"/>. 1 when
    /// that is 0 or the clip is not in the controller.
    /// </summary>
    private float FallStandUpSpeed()
    {
        if (fallStandUpSeconds <= 0f || animController.runtimeAnimatorController == null) return 1f;

        foreach (AnimationClip clip in animController.runtimeAnimatorController.animationClips)
        {
            if (clip != null && clip.name == FALL_STAND_UP_CLIP)
                return Mathf.Max(clip.length / fallStandUpSeconds, 0.01f);
        }
        return 1f;
    }

    private void SetKnockedDown(bool value)
    {
        if (!hasKnockedDownParam || knockedDownParam == value) return;
        knockedDownParam = value;
        animController.SetBool(KnockedDownHash, value);
    }

    /// <summary>
    /// Drops the stand-up and puts the player straight into Idle with control back — the wake-up
    /// cinematic's skip.
    ///
    /// Idle directly, not Play(standUp, 1f): an exit-time transition only fires when the state's
    /// time crosses it, and a state jumped straight onto its end never crosses it — the rig stayed
    /// frozen on the stand-up's last frame, walking included.
    /// </summary>
    public void SkipStandUp()
    {
        if (!IsStandingUp) return;
        EndStandUp();
        PlayIdle(0f);
    }

    private void PlayIdle(float blendSeconds)
    {
        int idle = Animator.StringToHash(IDLE_STATE_NAME);
        if (!animController.HasState(0, idle)) return;

        if (blendSeconds > 0f) animController.CrossFadeInFixedTime(idle, blendSeconds, 0);
        else animController.Play(idle, 0, 0f);
    }

    private void EndStandUp()
    {
        StandUpSecondsLeft = 0f;
        standUpPhase = EStandUpPhase.None;
        StandUpProgress = 1f;
        captureFallbackAt = -1f;

        // Still lying after a fall (a capture, a skip): the impact state's way out is this bool.
        SetKnockedDown(false);
    }

    /// <summary>Whether the player's own scene is one where the level starts with it lying down.</summary>
    private bool PlaysInitStandUpHere()
    {
        if (initStandUpScenes == null) return false;

        string sceneName = gameObject.scene.name;
        foreach (string allowed in initStandUpScenes)
        {
            if (allowed == sceneName) return true;
        }
        return false;
    }

    private bool TryGetStandUpState(EStandUp kind, out int hash)
    {
        string stateName = kind == EStandUp.AfterCapture ? captureStandUpState
                         : kind == EStandUp.AfterFall    ? fallStandUpState
                         : initStandUpState;
        hash = Animator.StringToHash(stateName);

        if (animController != null && animController.runtimeAnimatorController != null &&
            !string.IsNullOrEmpty(stateName) && animController.HasState(0, hash))
            return true;

        Debug.LogWarning($"[Player] The Animator has no state '{stateName}', so the player does not " +
                         "play that stand-up. Run Tools > Player > Setup Stand-Up Animations.", this);
        return false;
    }

    private void TickStandUp()
    {
        // The wake-up cinematic locks the camera from the black screen on. A flag and not an
        // event, so it is picked up whichever of the two scenes (player / LevelUI) loads first.
        if (!initStandUpHandled && WakeUpCinematicEvents.IsCameraLocked)
        {
            initStandUpHandled = true;
            HoldLyingPose(EStandUp.Init);
        }

        switch (standUpPhase)
        {
            case EStandUpPhase.Lying:
                // Held on frame 0: the state's only way out is its exit-time transition.
                animController.Play(standUpStateHash, 0, 0f);

                // The cinematic ended without ever opening the eyes (no ARC_01a in the bank).
                if (standUpKind == EStandUp.Init && !WakeUpCinematicEvents.IsCameraLocked)
                    PlayStandUp(EStandUp.Init);
                // The capture fade never reported the reveal.
                else if (standUpKind == EStandUp.AfterCapture && captureFallbackAt >= 0f &&
                         Time.unscaledTime >= captureFallbackAt)
                    PlayStandUp(EStandUp.AfterCapture);
                break;

            case EStandUpPhase.Knocked:
                // Scaled, like the Animator: a pause holds both.
                standUpElapsed += Time.deltaTime;
                if (standUpElapsed >= fallLyingSeconds) PlayStandUp(EStandUp.AfterFall);
                break;

            case EStandUpPhase.Playing:
                // Scaled, like the Animator: a pause holds both.
                standUpElapsed += Time.deltaTime;

                AnimatorStateInfo info = animController.GetCurrentAnimatorStateInfo(0);
                bool inState = info.shortNameHash == standUpStateHash;

                // The stand-up has taken over from the impact: its fallback way out is not needed.
                if (inState) SetKnockedDown(false);

                // In seconds at the state's own speed, so a sped-up clip is not waited out at 1x.
                if (inState) standUpClipSeconds = info.length;
                if (inState) StandUpProgress = Mathf.Clamp01(info.normalizedTime);

                // Real seconds to the clip's last frame, at the state's own speed.
                if (inState) StandUpSecondsLeft = info.length * (1f - Mathf.Clamp01(info.normalizedTime));

                // Play() only takes effect on the Animator's next update, so the first frames can
                // still report the previous state. The transition into Idle only starts on the
                // clip's last frame (exit time 1), so the whole clip has played by now.
                bool finished = inState ? info.normalizedTime >= 1f
                                        : standUpElapsed > 0.2f && !animController.IsInTransition(0);

                // The timeout counts from the clip's end, not from its start: a long clip must
                // never be cut short by it.
                bool timedOut = standUpElapsed >= standUpClipSeconds + standUpTimeout;

                if (finished || timedOut)
                {
                    EndStandUp();

                    // Normally the exit-time transition is already blending into Idle. If it did
                    // not fire (a frame hitch jumping past it, the timeout), hand over by hand
                    // rather than leave the rig on the stand-up's last frame.
                    if (inState && !animController.IsInTransition(0)) PlayIdle(0.2f);
                }
                break;
        }
    }

    /// <summary>
    /// Keeps the model <see cref="groundClearanceBlocks"/> PSX blocks above the floor at all times,
    /// and at least <see cref="standUpGroundClearance"/> from the moment the player lies down until
    /// the stand-up has blended into Idle — that part lowered in step with the blend (the Animator's
    /// own transition), so it is gone exactly when Idle's pose has taken over.
    ///
    /// Nothing actually goes through the floor: measured on the rig with the real Animator, the
    /// lowest point of the mesh stays within 1 mm of it in every clip (Idle, walk, run, crouch,
    /// push, the injured overrides and both stand-ups). What reads as a sunken sole is that zero
    /// clearance through the PSX filter, which takes each block's colour from one edge of it and so
    /// can drop up to a whole block of the shoe. Hence a lift of one block, measured from where the
    /// camera actually is: about 2 cm in gameplay, under 1 cm in the close stand-up shots.
    ///
    /// Only the model root moves; the capsule, the camera pivot and the colliders stay where
    /// physics put them. No clip in PlayerController animates the model root and the scripts only
    /// ever turn it (PlayerBody.forward), so the height written here is the only one it gets.
    /// </summary>
    private void UpdateModelHeight()
    {
        if (playerBody == null) return;

        float lift = Mathf.Max(GroundClearance(), standUpGroundClearance * StandUpClearanceWeight());

        Vector3 local = playerBody.localPosition;
        local.y = modelRestHeight + lift;
        playerBody.localPosition = local;
    }

    /// <summary>
    /// <see cref="groundClearanceBlocks"/> in metres at the feet: one PSX block is the height the
    /// camera sees at that distance divided by the grid's rows.
    /// </summary>
    private float GroundClearance()
    {
        if (groundClearanceBlocks <= 0f) return 0f;

        Camera cam = Camera.main;
        if (cam == null) return 0f;

        // Without the wake-up fisheye's lens opening: the feed shows the centre, where the player
        // is, at the normal FOV's scale.
        float fov = Mathf.Max(cam.fieldOfView - PlayerCameraFeed.LensFovOffset, 1f);
        float distance = Vector3.Distance(cam.transform.position, transform.position);
        float block = 2f * distance * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) / psxRows;
        return Mathf.Min(groundClearanceBlocks * block, MaxGroundClearance);
    }

    /// <summary>
    /// How much of <see cref="standUpGroundClearance"/> applies now: 1 while lying down and getting
    /// up, then falling with the blend into Idle, and 0 at rest.
    /// </summary>
    private float StandUpClearanceWeight()
    {
        float weight;
        if (IsStandingUp)
        {
            weight = 1f;
        }
        else if (standUpClearanceWeight <= 0f)
        {
            weight = 0f;
        }
        else
        {
            // While a state blends out it is still the current one. Past the clip's last frame
            // but before the blend has started, hold.
            weight = 0f;
            if (animController.GetCurrentAnimatorStateInfo(0).shortNameHash == standUpStateHash)
            {
                weight = animController.IsInTransition(0)
                    ? 1f - Mathf.Clamp01(animController.GetAnimatorTransitionInfo(0).normalizedTime)
                    : standUpClearanceWeight;
            }

            // Once the stand-up is over it only ever comes down.
            weight = Mathf.Min(weight, standUpClearanceWeight);
        }

        standUpClearanceWeight = weight;
        return weight;
    }

    /// <summary>The capture fade finished clearing at the checkpoint: get up.</summary>
    private void HandleCaptureRevealed()
    {
        if (standUpPhase == EStandUpPhase.Lying && standUpKind == EStandUp.AfterCapture)
            PlayStandUp(EStandUp.AfterCapture);
    }

    /// <summary>Arms the fallback in case <see cref="HandleCaptureRevealed"/> never comes.</summary>
    private void HandleCaptureResolved()
    {
        if (standUpPhase == EStandUpPhase.Lying && standUpKind == EStandUp.AfterCapture)
            captureFallbackAt = Time.unscaledTime + captureStandUpFallback;
    }
    private void HandleModuleExploded(ModuleRuntime runtime)
    {
        if (runtime == null || runtime.Data == null) return;
        ApplyPenalty(runtime.Data.Penalty, runtime.Data);
    }

    /// <summary>
    /// Applies the given module's penalty to the player. Idempotent per penalty type — calling
    /// twice with the same Legs data leaves the factor unchanged. Public so debug tools (or a
    /// future save-load) can restore penalty state without going through the module lifecycle.
    /// </summary>
    public void ApplyPenalty(PenaltyType type, ModuleData data)
    {
        if (data == null) return;

        switch (type)
        {
            case PenaltyType.Legs:
                MoveSpeedPenaltyFactor = Mathf.Clamp01(data.CojeraMultiplier);
                ApplyInjuredLocomotion();
                // The limp swings an arm out past the standard capsule (WIR-025) for the rest of
                // the run, same reason crouch does — see RefreshCapsuleRadius.
                RefreshCapsuleRadius();
                break;

            case PenaltyType.Chest:
                SprintPenaltyFactor = Mathf.Clamp01(1f - data.SprintReduction);
                // TODO(camera): start continuous camera shake (Perlin) using data.ShakeAmplitude /
                // data.ShakeFrequency when the CameraController exposes a shake API.
                break;

            case PenaltyType.Head:
                IsBlindnessActive = true;
                // The overlay itself is BlindnessOverlayView's job — it subscribes to
                // ModuleEvents.OnPenaltyApplied directly and filters by PenaltyType.Head.
                break;
        }
    }

    /// <summary>
    /// Switches to the injured animations for this penalty right away, without applying the
    /// gameplay penalty itself. Called by ModuleExplosionSequence on the frame the explosion VFX
    /// goes off on the body, so the idle turns hurt exactly when the hit is seen; the speed factor
    /// still lands later through <see cref="ApplyPenalty"/>. Idempotent, so that later call re-applies
    /// nothing visible.
    /// </summary>
    public void ShowInjuredAnimation(PenaltyType type)
    {
        if (type == PenaltyType.Legs) ApplyInjuredLocomotion();
    }

    /// <summary>
    /// Wraps the Animator's controller in an AnimatorOverrideController that starts out overriding
    /// nothing, so it behaves exactly like the original asset. <see cref="ApplyPenalty"/> can then
    /// drop the injured clips in later without ever touching runtimeAnimatorController — see the
    /// note above <see cref="injuredWalkClip"/> for why that distinction matters.
    ///
    /// Skipped entirely when neither clip is wired up, so a scene that has not been set up yet runs
    /// on the untouched controller instead of a wrapper that could never do anything.
    /// </summary>
    private void SetupClipOverrides()
    {
        if (injuredIdleClip == null && injuredWalkClip == null && injuredRunClip == null) return;
        if (animController == null || animController.runtimeAnimatorController == null) return;

        RuntimeAnimatorController source = animController.runtimeAnimatorController;
        clipOverrides = new AnimatorOverrideController(source) { name = source.name + " (runtime)" };
        animController.runtimeAnimatorController = clipOverrides;
    }

    /// <summary>
    /// Replaces the idle, walk and run clips with their injured versions. Idempotent — re-applying
    /// the same override is a no-op, so a second Legs penalty (or a debug tool replaying one) cannot
    /// stack or restart anything.
    /// </summary>
    private void ApplyInjuredLocomotion()
    {
        if (clipOverrides == null) return;

        if (injuredIdleClip != null) OverrideClip(IDLE_CLIP_NAME, injuredIdleClip);
        if (injuredWalkClip != null) OverrideClip(WALK_CLIP_NAME, injuredWalkClip);
        if (injuredRunClip != null) OverrideClip(RUN_CLIP_NAME, injuredRunClip);

        // Nothing in PlayerController branches on this today — the clip override is what changes
        // the animation. It is set anyway because the parameter already exists for exactly this
        // case, and a future layer or transition that wants to ask "is the player limping?" should
        // read the Animator rather than reach back into this component.
        if (animController != null) animController.SetBool(LEGS_HURT_PARAM, true);
    }

    /// <summary>
    /// Points <paramref name="originalName"/> at <paramref name="replacement"/>, warning instead of
    /// failing quietly when the controller has no clip by that name. The indexer accepts an unknown
    /// key without complaint, so renaming the clip inside Walking.fbx would otherwise just stop the
    /// limp from ever appearing, with nothing in the console to say why.
    /// </summary>
    private void OverrideClip(string originalName, AnimationClip replacement)
    {
        if (clipOverrides[originalName] == null)
        {
            Debug.LogWarning($"[Player] '{clipOverrides.runtimeAnimatorController.name}' has no clip " +
                             $"named '{originalName}', so '{replacement.name}' will never play. Was the " +
                             $"clip inside the source FBX renamed?", this);
            return;
        }

        clipOverrides[originalName] = replacement;
    }
}
