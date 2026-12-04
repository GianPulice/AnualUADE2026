using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>
/// The player reaches out with the arm nearest to what they take (a pickup, an item out of a reward
/// box), use (a door) or climb into (a locker). Push boxes are left out on purpose: they have their
/// own pushing animation. It is the scene's <see cref="IInteractionReach"/>: <see cref="InteractionManager"/>
/// asks it on the press, and where <see cref="SO_GrabGestureConfig"/> says so it waits the seconds
/// answered here before using the target, so the use lands when the hand does.
///
/// THE ARM GOES TO THE OBJECT, ALONG THE CLIP'S ARC, ON ITS OWN CLOCK. The point is where the
/// crosshair's probe hit the target, read at the press. The arm is chosen by distance from each
/// shoulder to that point, with a bias that gives the right hand the tie
/// (<see cref="SO_GrabGestureConfig.RightArmBias"/>). Every frame the hand is put on the clip's own
/// path (measured and stored in the config, mirrored for the right arm) plus the way from that path
/// to the object, by how far it has been pulled. The reach runs in three phases:
///   - OUT: from the main reach's start on the path (after the clip's wind-up) to its peak, in
///     0.18–0.28 s by how far the object is, pulled onto it as it goes. The end of OUT is the contact;
///   - HOLD: on the object, the fingers closed;
///   - RETURN: over the rest of the path, letting go of the object, back to the walking arm.
/// <see cref="ArmReachIK"/> then bends the arm to that hand and the clip's elbow, in LateUpdate, over
/// the pose the Animator has just left. Before it, <see cref="ReachBodyTurn"/> turns the torso and the
/// head toward the object; after it, <see cref="HandPose"/> faces the palm to it and closes the fingers.
///
/// THE ARM CAN NEVER GO BEHIND THE BODY. The direction to the object is clamped to
/// <see cref="SO_GrabGestureConfig.MaxAngleFromBody"/> either side of where the body faces; once the
/// object is past that angle (walking through the door being opened, turning away), the whole reach,
/// body turn included, fades out and hands the arm back to the walking pose.
///
/// Each arm has its own phase, so a second grab with the other hand lets the first arm finish coming
/// back. A second grab with the same arm goes on from where that arm is.
///
/// FALLBACK. If the rig's arm bones are not found, or the config turns the reach off, the old fixed
/// clip plays on the "Grab Arm" layer (left arm only, masked by what the clip animates), and the use
/// does not wait. Its weight starts at 0 and is faded in, held and faded out here; the clip starts and
/// ends in the rig's bind pose, not in the idle one, so the fades are what hide that.
/// </summary>
public class PlayerGrabGesture : MonoBehaviour, IInteractionReach
{
    [SerializeField] private SO_GrabGestureConfig config;
    [SerializeField] private PlayerStateManager player;

    private Animator animator;

    // ── Fallback clip ───────────────────────────────────────────────────────
    private int layer = -1;
    private int stateHash;
    private CancellationTokenSource gestureCts;

    // ── Reach (IK) ──────────────────────────────────────────────────────────
    private enum EPhase { Out, Hold, Return }

    private sealed class Arm
    {
        public bool IsLeft;
        public Transform Upper, Fore, Hand;
        public HandPose.Bones HandBones;

        public bool Active;
        public EPhase Phase;
        public float Time;              // seconds into the current phase
        public float OutSeconds;        // how long this reach's OUT lasts

        public Vector3 Target;
        public Vector3 PalmFacing;      // zero = leave the palm as animated

        // Where the current phase starts from: OUT and RETURN both start wherever the arm is, so a
        // reach taken over half way, or let go early, never jumps.
        public float FromPath, FromPull, FromWeight;

        // This frame's state, which the next phase starts from.
        public float Path, Pull, Weight;

        public bool IsComplete => Upper != null && Fore != null && Hand != null;
    }

    private readonly Arm rightArm = new Arm { IsLeft = false };
    private readonly Arm leftArm = new Arm { IsLeft = true };
    private ReachBodyTurn.Bones bodyBones;
    private bool bonesSearched;

    // Read off the profile when a reach starts (the bake can rewrite it while the editor runs).
    private float peakProgress = 0.7f;
    private float mainStart;

    // Seconds the fingers take to open again once the hand starts back: they let go of the object
    // first, then the arm comes away.
    private const float ReleaseShare = 0.35f;

    // Distances to the object, in arm lengths, between which OUT goes from its near to its far time.
    private const float NearReach = 0.5f;
    private const float FarReach = 1.3f;

    // The shortest OUT a reach taken over again can have.
    private const float MinOutSeconds = 0.06f;

    private void Awake()
    {
        if (player == null) player = GetComponentInParent<PlayerStateManager>();
        InteractionReach.Register(this);
    }

    private void OnDestroy()
    {
        InteractionReach.Unregister(this);
        Cancel();
    }

    private void OnDisable()
    {
        // A disabled player has no animation to blend into: leave the arms as the Animator has them.
        rightArm.Active = false;
        leftArm.Active = false;

        // Nor a turn left half done: back on, the body would finish it toward an old target.
        turnDegrees = turnSeconds = turnElapsed = turnApplied = 0f;
    }

    // ── IInteractionReach ───────────────────────────────────────────────────

    public bool TryBeginReach(IInteractable target, Vector3? point, Vector3? normal, out float secondsToContact)
    {
        secondsToContact = 0f;
        if (!isActiveAndEnabled || !IsGrab(target)) return false;

        // In the air (the Falling state): no reach and no turn, the use happens on the press.
        if (player != null && player.IsFalling) return false;

        if (TryStartReach(target, point, normal, out Arm arm))
        {
            // Waiting only makes sense if the hand will be seen getting there: an object past the
            // arm's angle that the body is not turning to (the player walking away from it) is used
            // on the press, as before.
            bool handArrives = turnSeconds > 0f ||
                               ArmReach.HeldByAngle(animator.transform, arm.Upper.position, arm.Target, config) > 0.5f;
            if (handArrives && WaitsForHand(target)) secondsToContact = arm.OutSeconds;
            return true;
        }

        // No reach: the old clip, and the use happens on the press.
        if (!Resolve()) return false;

        Cancel();
        gestureCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
        PlayAsync(gestureCts.Token).Forget();
        return true;
    }

    public void CancelReach()
    {
        BeginReturn(rightArm);
        BeginReturn(leftArm);
    }

    // The same set the probe keeps within the hand's reach. A locker only on the way in: getting out
    // is E from inside it, with nothing in front to reach for.
    private static bool IsGrab(IInteractable interactable) => InteractionProbe.IsTakenByHand(interactable);

    private bool WaitsForHand(IInteractable interactable)
    {
        if (config == null) return false;
        if (config.NothingWaitsWhileChased && NemesisEvents.IsChasing) return false;

        return interactable switch
        {
            PickupInteractable => config.PickupsWaitForHand,
            DoorInteractable => config.DoorsWaitForHand,
            PuzzleRewardBox => config.RewardBoxesWaitForHand,
            HidingSpot => config.LockersWaitForHand,
            _ => false,
        };
    }

    // ── Reach: the arm goes to the spot ─────────────────────────────────────

    private bool TryStartReach(IInteractable interactable, Vector3? point, Vector3? normal, out Arm arm)
    {
        arm = null;
        if (config == null || !config.ReachToObject || player == null) return false;
        if (animator == null) animator = player.AnimController;
        if (animator == null) return false;
        if (!ResolveBones()) return false;

        Vector3 target = point ?? FallbackPoint(interactable);
        if (float.IsNaN(target.x) || float.IsNaN(target.y) || float.IsNaN(target.z)) return false;

        // A door is touched on its leaf, at the near edge and at hand height. What the crosshair hit
        // is its interaction volume, which does not swing and spans both sides of the doorway: from
        // beside or behind the door that point was beyond the arm's angle and the door opened with
        // no hand at all.
        if (interactable is DoorInteractable door && TryLeafPoint(door, out Vector3 onLeaf, out Vector3 leafNormal))
        {
            target = onLeaf;
            normal = leafNormal;
        }

        PlanTurn(target);

        // The nearest arm; the right one keeps ties and anything within the bias.
        float toRight = (target - rightArm.Upper.position).magnitude;
        float toLeft = (target - leftArm.Upper.position).magnitude;
        arm = toLeft + config.RightArmBias < toRight ? leftArm : rightArm;

        peakProgress = ArmReach.PeakProgress(config.ReachProfile);
        mainStart = Mathf.Min(ArmReach.MainReachStart(config.ReachProfile, peakProgress), peakProgress);

        float armLength = (arm.Fore.position - arm.Upper.position).magnitude +
                          (arm.Hand.position - arm.Fore.position).magnitude;
        float reach = armLength > 1e-4f ? (target - arm.Upper.position).magnitude / armLength : FarReach;
        float outSeconds = Mathf.Lerp(config.ReachOutSecondsNear, config.ReachOutSecondsFar,
                                      Mathf.InverseLerp(NearReach, FarReach, reach));

        // Taken over while it is still out: on from where it is, in what is left of the way.
        if (arm.Active)
        {
            arm.FromPath = Mathf.Min(arm.Path, peakProgress);
            arm.FromPull = arm.Pull;
            arm.FromWeight = arm.Weight;
            outSeconds = Mathf.Max(MinOutSeconds, outSeconds * (1f - arm.Pull));
        }
        else
        {
            arm.FromPath = mainStart;
            arm.FromPull = 0f;
            arm.FromWeight = 0f;
            arm.Path = mainStart;
            arm.Pull = 0f;
            arm.Weight = 0f;
        }

        // Turning first takes time: the arm starts out with it and lands a little after it ends.
        if (turnSeconds > 0f) outSeconds += turnSeconds * TurnShareOfOut;

        arm.Target = target;
        arm.PalmFacing = PalmFacing(interactable, normal);
        arm.OutSeconds = outSeconds;
        arm.Phase = EPhase.Out;
        arm.Time = 0f;
        arm.Active = true;
        return true;
    }

    /// <summary>
    /// Where the palm should face, or zero to leave it: down onto a pickup (things are taken from
    /// above, whatever face of the item the crosshair touched), at the leaf of a door (the hit's
    /// normal, levelled, reversed), and against the face that was hit for the rest.
    /// </summary>
    private static Vector3 PalmFacing(IInteractable interactable, Vector3? normal)
    {
        if (interactable is PickupInteractable) return Vector3.down;
        if (!normal.HasValue) return Vector3.zero;

        Vector3 facing = -normal.Value;
        if (interactable is DoorInteractable) facing = Vector3.ProjectOnPlane(facing, Vector3.up);
        return facing.sqrMagnitude > 1e-6f ? facing.normalized : Vector3.zero;
    }

    /// <summary>
    /// The point of the door's leaf nearest to the player's hand height, and the leaf's face there
    /// (pointing back at the player). False with no solid leaf to touch.
    /// </summary>
    private bool TryLeafPoint(DoorInteractable door, out Vector3 point, out Vector3 normal)
    {
        point = normal = Vector3.zero;
        Collider leaf = door.LeafCollider;
        if (leaf == null || !leaf.enabled || !leaf.gameObject.activeInHierarchy) return false;

        Vector3 chest = (rightArm.Upper.position + leftArm.Upper.position) * 0.5f;
        Vector3 from = chest + Vector3.down * HandBelowShoulders;
        point = leaf.ClosestPoint(from);

        Vector3 back = Vector3.ProjectOnPlane(from - point, Vector3.up);
        if (back.sqrMagnitude < 1e-6f) return false;   // standing inside the leaf: keep the crosshair's
        normal = back.normalized;
        return true;
    }

    // ── Turning to face ─────────────────────────────────────────────────────

    // Degrees still to turn the body by, over turnSeconds; 0 = no turn under way.
    private float turnDegrees;
    private float turnSeconds;
    private float turnElapsed;
    private float turnApplied;

    // Metres below the shoulders a door is touched at: about where a handle is.
    private const float HandBelowShoulders = 0.35f;

    // Share of the turn's time that is added to the way out.
    private const float TurnShareOfOut = 0.6f;

    // Below this the player is giving movement input, and the movement state owns the heading.
    private const float StillInput = 0.01f;

    /// <summary>
    /// Decides whether the body turns toward the target, and by how much. Only standing still: while
    /// walking, the movement state turns the body toward the input every frame, and a turn here
    /// would fight it.
    /// </summary>
    private void PlanTurn(Vector3 target)
    {
        turnDegrees = turnSeconds = turnElapsed = turnApplied = 0f;
        if (player == null || player.PlayerBody == null || config.TurnToFaceAbove <= 0f) return;
        if (player.InputDir.sqrMagnitude > StillInput || player.IsHidden || player.IsInputFrozen) return;

        Transform bodyTransform = player.PlayerBody;
        Vector3 facing = Vector3.ProjectOnPlane(bodyTransform.forward, Vector3.up);
        Vector3 toTarget = Vector3.ProjectOnPlane(target - bodyTransform.position, Vector3.up);
        if (facing.sqrMagnitude < 1e-6f || toTarget.sqrMagnitude < 1e-4f) return;

        float yaw = Vector3.SignedAngle(facing, toTarget, Vector3.up);
        if (Mathf.Abs(yaw) <= config.TurnToFaceAbove) return;

        turnDegrees = yaw - Mathf.Sign(yaw) * config.TurnLeaveDegrees;
        // A minimum-jerk turn peaks at 1.875 times its average speed: the time is set so the peak is
        // the configured speed.
        turnSeconds = Mathf.Abs(turnDegrees) * 1.875f / config.TurnDegreesPerSecond;
    }

    /// <summary>Turns the body by this frame's share of the planned turn. Stops for good the moment
    /// the player moves: from then on the heading is the movement state's.</summary>
    private void AdvanceTurn(float deltaTime)
    {
        if (turnSeconds <= 0f || player == null || player.PlayerBody == null) return;

        if (player.InputDir.sqrMagnitude > StillInput || player.IsDisabled || player.IsFalling)
        {
            turnSeconds = 0f;
            return;
        }

        turnElapsed += deltaTime;
        float u = Mathf.Clamp01(turnElapsed / turnSeconds);
        float wanted = turnDegrees * MinimumJerk(u);
        float step = wanted - turnApplied;
        turnApplied = wanted;

        Transform bodyTransform = player.PlayerBody;
        bodyTransform.rotation = Quaternion.AngleAxis(step, Vector3.up) * bodyTransform.rotation;

        if (u >= 1f) turnSeconds = 0f;
    }

    // When the target was not picked by the crosshair (it has no hit point): the object itself.
    private static Vector3 FallbackPoint(IInteractable interactable)
    {
        if (interactable is Component component && component != null)
        {
            Collider collider = component.GetComponentInChildren<Collider>();
            return collider != null ? collider.bounds.center : component.transform.position;
        }
        return new Vector3(float.NaN, float.NaN, float.NaN);
    }

    // Looked up once, by name, under the Animator: the prefab needs no references for this.
    private bool ResolveBones()
    {
        if (!bonesSearched)
        {
            bonesSearched = true;
            string prefix = config.BonePrefix ?? string.Empty;
            FindBones(rightArm, prefix, "Right");
            FindBones(leftArm, prefix, "Left");
            bodyBones = ReachBodyTurn.Find(animator.transform, prefix, config.SpineBones);

            if (!rightArm.IsComplete || !leftArm.IsComplete)
            {
                Debug.LogWarning($"[{nameof(PlayerGrabGesture)}] Arm bones '{prefix}Right/LeftArm', " +
                                 $"'...ForeArm' and '...Hand' not found under '{animator.name}': the " +
                                 "grab gesture falls back to the fixed clip.", this);
            }
            else if (!rightArm.HandBones.IsComplete || !leftArm.HandBones.IsComplete)
            {
                Debug.LogWarning($"[{nameof(PlayerGrabGesture)}] Finger knuckles '{prefix}...HandIndex1' " +
                                 $"to '...HandPinky1' not found under '{animator.name}': the arms reach, " +
                                 "but the palm is not turned and the fingers do not close.", this);
            }
        }

        return rightArm.IsComplete && leftArm.IsComplete;
    }

    private void FindBones(Arm arm, string prefix, string side)
    {
        Transform root = animator.transform;
        arm.Upper = FindDeep(root, prefix + side + "Arm");
        arm.Fore = FindDeep(root, prefix + side + "ForeArm");
        arm.Hand = FindDeep(root, prefix + side + "Hand");
        arm.HandBones = HandPose.Find(root, prefix, arm.IsLeft);
    }

    private static Transform FindDeep(Transform parent, string boneName)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child.name == boneName) return child;

            Transform deeper = FindDeep(child, boneName);
            if (deeper != null) return deeper;
        }
        return null;
    }

    /// <summary>Sends an arm that is out back to the walking pose from where it is, without the
    /// hold: the use it was reaching for is not going to happen.</summary>
    private void BeginReturn(Arm arm)
    {
        if (!arm.Active || arm.Phase == EPhase.Return) return;

        arm.FromPath = arm.Path;
        arm.FromPull = arm.Pull;
        arm.FromWeight = arm.Weight;
        arm.Phase = EPhase.Return;
        arm.Time = 0f;
    }

    // ── Every frame ─────────────────────────────────────────────────────────

    // After the Animator, so the bones are in this frame's pose when they are bent. Time is scaled,
    // like the manager's wait for the contact: a pause holds both.
    private void LateUpdate()
    {
        if (config == null || animator == null) return;

        float deltaTime = UnityEngine.Time.deltaTime;

        // The whole body first, the arm's limits are measured from where it faces.
        AdvanceTurn(deltaTime);

        Advance(rightArm, deltaTime);
        Advance(leftArm, deltaTime);

        // The body first: the arm reaches from where the turn leaves the shoulder.
        TurnBody();

        ApplyArm(rightArm);
        ApplyArm(leftArm);
    }

    /// <summary>Moves an arm's phase on and works out this frame's path, pull and weight.</summary>
    private void Advance(Arm arm, float deltaTime)
    {
        if (!arm.Active) return;

        arm.Time += deltaTime;
        float blend = Mathf.Max(0f, config.ReachBlendSeconds);

        switch (arm.Phase)
        {
            case EPhase.Out:
            {
                float u = arm.OutSeconds > 0f ? Mathf.Clamp01(arm.Time / arm.OutSeconds) : 1f;
                float s = OutCurve(u, config.ReachOutSnap);
                arm.Path = Mathf.Lerp(arm.FromPath, peakProgress, s);
                arm.Pull = Mathf.Lerp(arm.FromPull, 1f, s);

                float blendIn = Mathf.Min(blend, arm.OutSeconds);
                float w = blendIn > 0f ? Mathf.SmoothStep(0f, 1f, arm.Time / blendIn) : 1f;
                arm.Weight = Mathf.Lerp(arm.FromWeight, 1f, w);

                if (u >= 1f) NextPhase(arm, EPhase.Hold);
                break;
            }

            case EPhase.Hold:
                arm.Path = peakProgress;
                arm.Pull = 1f;
                arm.Weight = 1f;
                if (arm.Time >= config.ReachHoldSeconds) NextPhase(arm, EPhase.Return);
                break;

            case EPhase.Return:
            {
                float seconds = Mathf.Max(0.05f, config.ReachReturnSeconds);
                float r = Mathf.Clamp01(arm.Time / seconds);
                float s = MinimumJerk(r);
                arm.Path = Mathf.Lerp(arm.FromPath, 1f, s);
                arm.Pull = arm.FromPull * (1f - s);

                // The last stretch blends back onto the walking arm.
                float blendOut = Mathf.Min(blend, seconds);
                float fade = blendOut > 0f ? Mathf.SmoothStep(0f, 1f, (arm.Time - (seconds - blendOut)) / blendOut) : 0f;
                arm.Weight = arm.FromWeight * (1f - fade);

                if (r >= 1f) arm.Active = false;
                break;
            }
        }
    }

    private static void NextPhase(Arm arm, EPhase phase)
    {
        arm.Phase = phase;
        arm.Time = 0f;
        arm.FromPath = arm.Path;
        arm.FromPull = arm.Pull;
        arm.FromWeight = arm.Weight;
    }

    /// <summary>
    /// The way out, 0 to 1 over 0 to 1: a minimum-jerk bell (how a reach that is aimed moves: slow
    /// start, fast middle, slow arrival) mixed with an ease-out (fast start, settling onto the
    /// object) by <paramref name="snap"/>. Both start and end still, and arrive exactly at 1.
    /// </summary>
    private static float OutCurve(float u, float snap)
    {
        float easeOut = 1f - (1f - u) * (1f - u) * (1f - u);
        return Mathf.Lerp(MinimumJerk(u), easeOut, Mathf.Clamp01(snap));
    }

    private static float MinimumJerk(float u) => u * u * u * (10f + u * (-15f + 6f * u));

    /// <summary>
    /// The torso and the head go with the arm that is furthest into its reach: they turn as the
    /// hand goes out (the head a little ahead of it), and come back as it does.
    /// </summary>
    private void TurnBody()
    {
        Arm lead = Lead(Lead(null, rightArm), leftArm);
        if (lead == null || bodyBones == null) return;

        float held = ArmReach.HeldByAngle(animator.transform, lead.Upper.position, lead.Target, config);
        float torso = lead.Weight * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(lead.Pull * 1.4f)) * held;
        float head = lead.Weight * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(lead.Pull * 2.5f)) * held;

        // What the stretched arm is short of, measured on this frame's pose before anything turns.
        float armLength = (lead.Fore.position - lead.Upper.position).magnitude +
                          (lead.Hand.position - lead.Fore.position).magnitude;
        float shortBy = (lead.Target - lead.Upper.position).magnitude - config.WristStandoff
                      - armLength * Mathf.Max(config.MaxReachFraction, config.FullStretchFraction);

        ReachBodyTurn.Apply(animator.transform, bodyBones, lead.Target, torso, head, shortBy, config);
    }

    // Of the two, the one further into its reach (null = neither is out).
    private static Arm Lead(Arm best, Arm candidate)
    {
        if (!candidate.Active) return best;
        if (best == null) return candidate;
        return Amount(candidate) > Amount(best) ? candidate : best;
    }

    private static float Amount(Arm arm) => arm.Weight * Mathf.Max(arm.Pull, 0.35f);

    private void ApplyArm(Arm arm)
    {
        if (!arm.Active || !arm.IsComplete) return;

        float weight = ArmReach.Apply(animator.transform, arm.Upper, arm.Fore, arm.Hand, arm.IsLeft,
                                      arm.Target, arm.Path, peakProgress, arm.Pull, arm.Weight, config);
        if (weight <= 0f || arm.HandBones == null || !arm.HandBones.IsComplete) return;

        // The palm turns as the hand nears the object, the fingers close on it and, on the way back,
        // let go of it before the arm comes away.
        float near = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 1f, arm.Pull));
        float grip = arm.Phase == EPhase.Return
            ? 1f - Mathf.SmoothStep(0f, 1f, arm.Time / Mathf.Max(0.05f, config.ReachReturnSeconds * ReleaseShare))
            : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 1f, arm.Pull));
        if (arm.Phase == EPhase.Return) grip *= arm.FromPull;

        if (arm.PalmFacing != Vector3.zero)
            HandPose.AlignPalm(arm.HandBones, arm.PalmFacing, weight * near * config.PalmToSurface, config.MaxPalmTurnDegrees);

        HandPose.Curl(arm.HandBones, config.FingerCurlDegrees, weight * grip);
    }

    // ── Fallback: the fixed clip ────────────────────────────────────────────

    private bool Resolve()
    {
        if (config == null || player == null) return false;
        if (animator == null) animator = player.AnimController;
        if (animator == null) return false;
        if (layer < 0)
        {
            layer = animator.GetLayerIndex(config.LayerName);
            stateHash = Animator.StringToHash(config.StateName);
            if (layer < 0 || !animator.HasState(layer, stateHash))
            {
                Debug.LogWarning($"[{nameof(PlayerGrabGesture)}] No layer '{config.LayerName}' with state " +
                                 $"'{config.StateName}' in the player's Animator: no grab gesture.", this);
                layer = -1;
                return false;
            }
            animator.SetLayerWeight(layer, 0f);
        }
        return true;
    }

    private void Cancel()
    {
        if (gestureCts == null) return;
        gestureCts.Cancel();
        gestureCts.Dispose();
        gestureCts = null;
    }

    private async UniTaskVoid PlayAsync(CancellationToken token)
    {
        float startWeight = animator.GetLayerWeight(layer);
        animator.Play(stateHash, layer, 0f);
        animator.SetFloat(SpeedParam, config.Speed);
        try
        {
            // How long the gesture lasts on screen: the clip's own length over the state's speed (the
            // config's, through the grabSpeed parameter), read once the state is playing.
            await UniTask.Yield(PlayerLoopTiming.Update, token);
            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(layer);
            AnimatorClipInfo[] clips = animator.GetCurrentAnimatorClipInfo(layer);
            float clipLength = clips.Length > 0 && clips[0].clip != null ? clips[0].clip.length : state.length;
            float rate = Mathf.Abs(state.speed * state.speedMultiplier);
            float length = Mathf.Max(0.05f, rate > 0.001f ? clipLength / rate : clipLength);

            float fadeIn = Mathf.Min(config.FadeInSeconds, length * 0.5f);
            float fadeOut = Mathf.Min(config.FadeOutSeconds, length * 0.5f);

            await FadeWeight(startWeight, 1f, fadeIn, token);
            float hold = length - fadeIn - fadeOut;
            if (hold > 0f) await UniTask.Delay(TimeSpan.FromSeconds(hold), cancellationToken: token);
            await FadeWeight(1f, 0f, fadeOut, token);
        }
        catch (OperationCanceledException)
        {
            // A new gesture took over and fades in from wherever this one was left.
            return;
        }
        animator.SetLayerWeight(layer, 0f);
    }

    private static readonly int SpeedParam = Animator.StringToHash("grabSpeed");

    private async UniTask FadeWeight(float from, float to, float seconds, CancellationToken token)
    {
        if (seconds <= 0f) { animator.SetLayerWeight(layer, to); return; }
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            // Smoothstep: eases in and out instead of a linear ramp.
            float k = t / seconds;
            animator.SetLayerWeight(layer, Mathf.Lerp(from, to, k * k * (3f - 2f * k)));
            await UniTask.Yield(PlayerLoopTiming.Update, token);
        }
        animator.SetLayerWeight(layer, to);
    }
}
