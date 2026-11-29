using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Interaction system driven by the crosshair.
///
/// The cast is fired through the crosshair's exact viewport point (see
/// <see cref="SO_InteractionManager.CrosshairViewportPoint"/>) so what the reticle covers is
/// literally what gets picked. The REACH, however, is measured from the player and not from the
/// camera: this is a third person rig, the camera orbits ~3.4 m behind and above the character,
/// and a budget spent from there is mostly empty air between the lens and the player's hands.
/// <see cref="InteractionProbe"/> does both by starting the cast at the point of the crosshair ray
/// closest to the player — everything between the camera and the character (their own body, the
/// wall the Deoccluder pinched the camera into) is behind the start and simply cannot interfere.
///
/// Occlusion is resolved with two casts instead of one combined mask so that interaction volumes
/// may be triggers. A door's interaction box has to be a trigger: it is authored on the door root
/// and does not swing with the hinge, so as a solid collider it walls the doorway shut forever.
/// </summary>
public class InteractionManager : Singleton<InteractionManager>
{
    [Header("Config")]
    [Tooltip("Reach, layers, crosshair position and cast radius.")]
    [SerializeField] private SO_InteractionManager config;

    public SO_InteractionManager Config => config;

    private Camera playerCamera;

    private IInteractable currentInteractable;
    private IInteractable lastInteractable;
    public IInteractable CurrentInteractable => currentInteractable;

    // Where the crosshair's probe hit the current target this frame, for the arm that reaches out
    // when it is used. Only set when the probe picked the target: a forced or zone target has none.
    private Vector3 currentHitPoint;
    private Vector3 currentHitNormal;
    private bool hasHitPoint;

    // A use waiting for the hand (see IInteractionReach): the target the player pressed E on, and
    // the task that runs Interact() once the arm is there. While it is set nothing else is targeted
    // or used, and the prompt stays down: the press has been taken.
    private IInteractable pendingInteractable;
    private CancellationTokenSource pendingCts;

    // While non-null, this replaces the crosshair raycast as the active target. Used by
    // interactables that latch on once picked up (a push box the player is currently pushing) so
    // E keeps working even if the camera swings and the reticle slides off the mesh. Cleared
    // with ClearForcedInteractable(this) so a stale owner cannot steal the lock.
    private IInteractable forcedInteractable;

    // What the place the player is standing in offers (a LookDownTrigger's "Look down"). The lowest
    // priority of the three: it is the target only while the crosshair is on nothing else, so a door
    // or a lever under the reticle still wins, and so does a forced target. Cleared with
    // ClearZoneInteractable(this), for the same stale-owner reason as the forced one.
    private IInteractable zoneInteractable;

    // Cooldown between E presses to avoid double activations.
    private const float InteractCooldown = 0.2f;
    private float lastInteractTime = -999f;

    // E pressed during the cooldown to let go of a box in hand. Kept and honoured the moment the
    // cooldown ends instead of being dropped: grabbing and letting go within 0.2 s used to swallow
    // the second press and leave the player pushing ("E does not work"). Only for releasing a held
    // box (the box pinned as the forced target), so every other interactable keeps the plain
    // cooldown and a double press on a door, a lever or a locker still counts once.
    private bool bufferedBoxRelease;

    private void Awake()
    {
        CreateSingleton(true);
        SuscribeToOnSceneLoadedEvent();
        RefreshCamera();
    }

    private void Update()
    {
        RefreshCamera();

        // If a modal UI is open or the game is paused, we do not process interactions. Nor while
        // the player is lying on the floor or getting up, nor while a cinematic owns the screen:
        // Camera.main is then the shot's camera, and whatever it is aimed at (a reward box opening)
        // would light up and take the prompt.
        if (PauseManager.IsGameplayInputBlocked ||
            CinematicState.IsPlaying ||
            (PlayerRegistry.Current != null && PlayerRegistry.Current.IsStandingUp))
        {
            bufferedBoxRelease = false;   // a press from before the pause/cinematic is stale by now

            // A grab on its way to the hand survives a pause (its wait is in scaled time and holds
            // with the game) but not a cinematic or a stand-up: those take the body.
            if (pendingInteractable != null && !PauseManager.IsGameplayInputBlocked) CancelPending();

            if (currentInteractable != null)
            {
                currentInteractable = null;
                lastInteractable = null;
                InteractionEvents.TargetChanged(null);
            }
            return;
        }

        // The press is taken and the hand is on its way: nothing is targeted until it lands. Caught
        // meanwhile, the grab is dropped at once, so the arm does not go on reaching into the
        // capture's own animation.
        if (pendingInteractable != null)
        {
            PlayerStateManager player = PlayerRegistry.Current;
            if (player != null && player.IsDisabled) CancelPending();
            return;
        }

        UpdateCurrentInteractable();
        Interact();
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        CancelPending();
    }

    private void SuscribeToOnSceneLoadedEvent()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        RefreshCamera();
    }

    private void RefreshCamera()
    {
        if (playerCamera == null)
        {
            playerCamera = Camera.main;
        }
    }

    private void UpdateCurrentInteractable()
    {
        hasHitPoint = false;
        IInteractable detected = forcedInteractable != null
            ? forcedInteractable
            : RaycastForInteractable();

        // Nothing under the crosshair: fall back to what the player's surroundings offer.
        if (detected == null && IsAlive(zoneInteractable)) detected = zoneInteractable;

        if (detected != lastInteractable)
        {
            lastInteractable = detected;
            currentInteractable = detected;

            InteractionEvents.TargetChanged(currentInteractable);
        }
    }

    /// <summary>
    /// Pins <paramref name="target"/> as the active interactable until <see cref="ClearForcedInteractable"/>
    /// is called with the same reference. Used by interactables that own the interaction until the
    /// player explicitly ends it — a push box being pushed keeps responding to E even if the crosshair
    /// slides off it. Passing null is equivalent to clearing.
    /// </summary>
    /// <summary>
    /// Pins <paramref name="target"/> as the active interactable until <see cref="ClearForcedInteractable"/>
    /// is called with the same reference. Used by interactables that own the interaction until the
    /// player explicitly ends it — a push box being pushed keeps responding to E even if the crosshair
    /// slides off it. Passing null is equivalent to clearing.
    ///
    /// Does NOT touch <c>lastInteractable</c>: the natural diff in the next Update fires
    /// TargetChanged only when the target actually changes. If the pinned target is the same as
    /// what the player was already looking at (typical when grabbing a box you were aiming at),
    /// the caller should follow up with <see cref="InteractionEvents.RequestPromptRefresh"/> to
    /// refresh the prompt text — the target did not change, only its state did.
    /// </summary>
    public void SetForcedInteractable(IInteractable target)
    {
        forcedInteractable = target;
    }

    /// <summary>
    /// Clears the forced target only if it is still <paramref name="owner"/>. Prevents a stale caller
    /// that lost ownership (e.g. the box was locked into its basket in the meantime) from unpinning
    /// a different, currently-forced interactable.
    /// </summary>
    /// <summary>
    /// Clears the forced target only if it is still <paramref name="owner"/>. Prevents a stale caller
    /// that lost ownership (e.g. the box was locked into its basket in the meantime) from unpinning
    /// a different, currently-forced interactable.
    ///
    /// Deliberately leaves <c>lastInteractable</c> alone so the next Update's raycast fires
    /// TargetChanged(null) if the crosshair is no longer on the previously-pinned target, and
    /// stays silent when it still is. In the "still on it" case the caller should also fire
    /// <see cref="InteractionEvents.RequestPromptRefresh"/> to update the prompt text for the
    /// new state of the same interactable (e.g. "push" → "stop pushing").
    /// </summary>
    public void ClearForcedInteractable(IInteractable owner)
    {
        if (owner == null || ReferenceEquals(forcedInteractable, owner))
        {
            forcedInteractable = null;
        }
    }


    /// <summary>
    /// Offers <paramref name="target"/> as the prompt of the place the player is standing in. It is
    /// the target only while the crosshair is on nothing else — see <c>zoneInteractable</c> — and
    /// stays until <see cref="ClearZoneInteractable"/> is called with the same reference. There is
    /// one slot: a caller whose volumes overlap decides which of them owns it.
    /// </summary>
    public void SetZoneInteractable(IInteractable target)
    {
        zoneInteractable = target;
    }

    /// <summary>
    /// Clears the zone target only if it is still <paramref name="owner"/>, so a trigger the player
    /// has already left cannot take down the prompt of the one they walked into. Null clears it
    /// whoever owns it.
    /// </summary>
    public void ClearZoneInteractable(IInteractable owner)
    {
        if (owner == null || ReferenceEquals(zoneInteractable, owner))
        {
            zoneInteractable = null;
        }
    }

    // A raw `!= null` on an IInteractable skips UnityEngine.Object's fake-null overload, so a zone
    // trigger destroyed with the player inside would stay "alive" here. See InteractionPromptView.IsAlive.
    private static bool IsAlive(IInteractable target)
    {
        if (target == null) return false;
        if (target is UnityEngine.Object unityObj) return unityObj != null;
        return true;
    }

    private IInteractable RaycastForInteractable()
    {
        // Camera.main is the CinemachineBrain camera, i.e. the one actually rendering the frame
        // the crosshair is drawn over — not the CinemachineCamera rig, whose transform lags the
        // brain by a frame and is not what ScreenPointToRay would agree with.
        IInteractable found = InteractionProbe.Find(playerCamera, PlayerRegistry.Current, config,
                                                    out RaycastHit hit);
        if (found != null)
        {
            currentHitPoint = hit.point;
            currentHitNormal = hit.normal;
            hasHitPoint = true;
        }
        return found;
    }

    /// <summary>The target is a box the player is holding: E on it lets go.</summary>
    private bool TargetIsHeldBox =>
        currentInteractable is PushableBox && ReferenceEquals(currentInteractable, forcedInteractable);

    private void Interact()
    {
        bool pressed = GameInput.InteractPressed;

        if (Time.unscaledTime - lastInteractTime < InteractCooldown)
        {
            if (pressed && TargetIsHeldBox) bufferedBoxRelease = true;
            return;
        }

        if (!pressed)
        {
            if (!bufferedBoxRelease) return;
            bufferedBoxRelease = false;
            if (!TargetIsHeldBox) return;   // let go some other way meanwhile (basket, capture)
        }
        bufferedBoxRelease = false;

        if (currentInteractable == null) return;
        if (!currentInteractable.CanInteract())
        {
            // Give the interactable a chance to react to the refused press (e.g. a locked door
            // rattling instead of being silent). Cooldown is still bumped so a held key does not
            // fire the feedback every frame.
            lastInteractTime = Time.unscaledTime;
            if (currentInteractable is BaseRangeInteractable blocked)
                blocked.OnInteractAttemptBlocked();
            return;
        }

        lastInteractTime = Time.unscaledTime;

        IInteractable interactableToUse = currentInteractable;
        bool wasRepeatable = interactableToUse.IsRepeatable();

        // Read before Interact: a pickup disables itself there, and the point is where it was.
        Vector3? hitPoint = hasHitPoint ? currentHitPoint : (Vector3?)null;
        Vector3? hitNormal = hasHitPoint ? currentHitNormal : (Vector3?)null;

        // The hand reaches first and the target is used when it gets there. The prompt goes down
        // now, so the press reads as taken; detection picks up again once the use has run.
        IInteractionReach reach = InteractionReach.Current;
        if (reach != null &&
            reach.TryBeginReach(interactableToUse, hitPoint, hitNormal, out float secondsToContact) &&
            secondsToContact > 0f)
        {
            pendingInteractable = interactableToUse;
            currentInteractable = null;
            lastInteractable = null;
            InteractionEvents.TargetChanged(null);

            pendingCts = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            CommitOnContactAsync(interactableToUse, hitPoint, wasRepeatable, secondsToContact, pendingCts.Token).Forget();
            return;
        }

        Use(interactableToUse, hitPoint, wasRepeatable);
    }

    private void Use(IInteractable target, Vector3? hitPoint, bool wasRepeatable)
    {
        target.Interact();
        InteractionEvents.Interacted(target, hitPoint);

        if (!wasRepeatable)
        {
            currentInteractable = null;
            lastInteractable = null;
            InteractionEvents.TargetChanged(null);
        }
    }

    /// <summary>
    /// Runs the use the press asked for once the hand is on the target. Scaled time, like the arm:
    /// a pause holds both. Checked again on arrival, since a few tenths of a second have gone by: a
    /// target that is gone or refuses now is dropped without the "blocked" feedback (the player did
    /// not press anything new), and so is one the player can no longer act on (captured, in a
    /// cinematic).
    /// </summary>
    private async UniTaskVoid CommitOnContactAsync(IInteractable target, Vector3? hitPoint, bool wasRepeatable,
                                                   float seconds, CancellationToken token)
    {
        try
        {
            await UniTask.Delay(TimeSpan.FromSeconds(seconds), DelayType.DeltaTime, PlayerLoopTiming.Update, token);

            // A modal that opened meanwhile without pausing (the inventory) holds the use too.
            await UniTask.WaitWhile(() => PauseManager.IsGameplayInputBlocked, PlayerLoopTiming.Update, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        pendingInteractable = null;
        pendingCts?.Dispose();
        pendingCts = null;

        PlayerStateManager player = PlayerRegistry.Current;
        bool playerCanAct = player == null || (!player.IsDisabled && !player.IsStandingUp);

        if (!IsAlive(target) || !playerCanAct || CinematicState.IsPlaying || !target.CanInteract())
        {
            InteractionReach.Current?.CancelReach();
            return;
        }

        // The cooldown counts from the use, not from the press, so a double press cannot land a
        // second use straight after the first one.
        lastInteractTime = Time.unscaledTime;
        Use(target, hitPoint, wasRepeatable);
    }

    private void CancelPending()
    {
        if (pendingCts == null && pendingInteractable == null) return;

        pendingCts?.Cancel();
        pendingCts?.Dispose();
        pendingCts = null;
        pendingInteractable = null;
        InteractionReach.Current?.CancelReach();
    }
}
