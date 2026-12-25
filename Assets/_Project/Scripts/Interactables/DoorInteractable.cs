using System.Collections;
using UnityEngine;
using UnityEngine.AI;

public class DoorInteractable : BaseRangeInteractable
{
    [SerializeField] private SO_DoorData doorData;

    [Header("Opening animation (hinged door)")]
    [Tooltip("Pivot transform the door rotates around. Place it at the hinge edge so the mesh " +
             "swings correctly. In variants, only change the mesh under the hinge — keep the " +
             "hinge itself where it is.")]
    [SerializeField] private Transform hinge;
    [Tooltip("Degrees to rotate on the hinge local Y axis when opening. Use a negative value to " +
             "swing the other way.")]
    [SerializeField] private float openAngle = 90f;
    [Tooltip("Total duration of the swing, in seconds.")]
    [SerializeField, Min(0.01f)] private float openDuration = 0.6f;

    [Header("Nemesis")]
    [Tooltip("Whether the Nemesis can open this door on its way through. Turn it off on doors " +
             "that are meant to be a safe haven.\n\n" +
             "The NavMeshObstacle that makes a closed door genuinely closed for pathfinding is " +
             "now added automatically — see Auto Carve Nav Mesh below.")]
    [SerializeField] private bool nemesisCanOpen = true;

    [Tooltip("Whether the Nemesis can force the door even when it is locked or gated behind an " +
             "unsolved puzzle. On is the Mr. X behaviour: locks do not exist for it. Off keeps it " +
             "out until the PLAYER has unlocked the door once (carrying the key or having solved " +
             "the puzzle is not enough): until then the doorway is carved out of the NavMesh, so its " +
             "paths go around instead of into the leaf. After the first unlock it is an ordinary door.")]
    [SerializeField] private bool nemesisCanForceLocked = true;

    [Tooltip("Give the swinging leaf a NavMeshObstacle on Awake, when it has none.\n\n" +
             "ON by default. A NavMeshAgent ignores physics colliders entirely, and the leaf is left " +
             "out of the bake (the NavMeshModifier on the hinge, or a scene that does not bake " +
             "Default), so without the obstacle the monster walks through the panel.\n\n" +
             "A door the Nemesis may not open (sealed by a sequence, or Nemesis Can Open off) carves " +
             "the doorway whatever this says: see RefreshNemesisBlock.\n\n" +
             "It only CARVES when Nemesis Can Open is off (a safe-haven door is a wall for it). " +
             "On a door it can open, carving would erase the doorway from its paths and it would " +
             "never walk up to the door to open it.\n\n" +
             "Turn it off only for a door that already carries a hand-tuned obstacle whose shape " +
             "does not match the leaf collider.")]
    [SerializeField] private bool autoCarveNavMesh = true;

    private Quaternion hingeClosedLocalRot;
    private bool isOpen;
    private bool isAnimating;
    // The swing in progress, so a slam can cut it short (see Slam).
    private Coroutine swing;
    private bool wasEverOpened;
    // When the "locked door" bump is still audibly playing. Player mashing E while the clip is
    // ringing must not stack another instance on top; we skip until Time.unscaledTime passes this.
    // unscaledTime because the sound uses ignoreListenerPause and would otherwise stop being
    // rate-limited while the game is paused.
    private float blockedSoundBusyUntil;
    // Sign applied to openAngle for the CURRENT open cycle. Recomputed at every OpenDoor call from
    // the position of whoever is opening (player or Nemesis), so the leaf always swings AWAY from
    // them. Cached until CloseDoor so the reverse animation lands exactly back on the closed rot.
    private float openedSign = 1f;

    // Set by a scripted sequence (the escape lock-down), independent of the key / puzzle lock in
    // doorData: nothing here is saved, so a reload brings the door back the way the scene has it.
    private bool sequenceLocked;

    // What PuzzleStateManager remembers this door as unlocked under. Not the bare DoorId: several
    // doors share one SO_DoorData (the two stair doors, the two valve-room doors), and each of them
    // is its own lock that asks for the key once. See BuildLockId.
    private string lockId;

    public bool IsOpen => isOpen;
    public bool IsAnimating => isAnimating;

    /// <summary>Sealed by a sequence: nobody opens it, whatever its SO_DoorData says — not the
    /// player, and not the Nemesis either (<see cref="TryOpenForNemesis"/> refuses it, even on a door
    /// that lets it force locks). The escape seals the hub behind the player; the Nemesis charging a
    /// player backed against that door used to swing it open and hand them the safe zone back.</summary>
    public bool IsSequenceLocked => sequenceLocked;

    public void SetSequenceLocked(bool locked)
    {
        if (sequenceLocked == locked) return;
        sequenceLocked = locked;
        RefreshNemesisBlock();
        InteractionEvents.RequestPromptRefresh();
    }

    /// <summary>Swinging shut right now — by the player's hand or a slam — as opposed to opening.
    /// The Nemesis shoves a door that is closing in its face back open (<see cref="TryOpenForNemesis"/>).
    /// </summary>
    public bool IsClosing => isAnimating && isOpen;

    /// <summary>Seconds the leaf takes to swing open. The Nemesis reads it to know how long to
    /// hold back before crossing, instead of duplicating the number on its own component.</summary>
    public float OpenDuration => openDuration;

    /// <summary>Where the leaf pivots. Its own position when the door has no hinge.</summary>
    public Vector3 HingePosition => hinge != null ? hinge.position : transform.position;

    /// <summary>
    /// How far from the hinge, horizontally, the leaf reaches: anything closer than this can be hit
    /// when it swings. For scripts that shut a door on their own (the escape) and must not sweep
    /// the leaf through the player. Measured on the leaf's bounds, so slightly generous.
    /// </summary>
    public float SwingReach
    {
        get
        {
            if (hinge == null) return 0f;

            Vector3 pivot = hinge.position;
            float reach = 0f;
            foreach (Renderer r in hinge.GetComponentsInChildren<Renderer>())
            {
                Bounds b = r.bounds;
                for (int corner = 0; corner < 4; corner++)
                {
                    Vector3 p = new Vector3((corner & 1) == 0 ? b.min.x : b.max.x, pivot.y,
                                            (corner & 2) == 0 ? b.min.z : b.max.z);
                    reach = Mathf.Max(reach, Vector3.Distance(p, pivot));
                }
            }
            return reach;
        }
    }

    public bool NemesisCanOpen => nemesisCanOpen;

    /// <summary>Kept shut against the Nemesis by its own lock: it may not force locks here
    /// (<see cref="nemesisCanForceLocked"/> off), the door has a key or puzzle requirement, and the
    /// player has not unlocked it yet. While true the doorway is a wall for its paths
    /// (<see cref="RefreshNemesisBlock"/>).</summary>
    private bool LockedForNemesis =>
        !nemesisCanForceLocked && !wasEverOpened && doorData != null &&
        (doorData.RequiredKey != null || !string.IsNullOrWhiteSpace(doorData.RequiredCompletedPuzzleId));

    /// <summary>Whether a collider belongs to the swinging leaf (it hangs off the hinge) rather than to
    /// the frame. For NemesisDoorUser: rubbing a frame is walking through a doorway, not bumping a
    /// door.</summary>
    public bool IsLeaf(Collider collider) =>
        hinge != null && collider != null && collider.transform.IsChildOf(hinge);

    /// <summary>The swinging panel's solid collider, or null: for whoever has to touch the door itself
    /// rather than its interaction volume (the player's hand, <see cref="PlayerGrabGesture"/>).</summary>
    public Collider LeafCollider => hinge != null ? FindLeafCollider() : null;

protected override void Awake()
    {
        base.Awake();

        CacheClosedRotation();

        // Before RefreshNemesisBlock, which asks whether the player already unlocked this door.
        lockId = BuildLockId();
        wasEverOpened = lockId != null && PuzzleStateManager.Exists &&
                        PuzzleStateManager.Instance.IsDoorOpened(lockId);

        // After CacheClosedRotation, which is what validates the hinge reference this
        // depends on, and before ApplyOpenStateImmediate below: a door restored as already
        // open has to carve where the leaf actually ENDS UP, not where it started.
        EnsureNavMeshObstacle();
        RefreshNemesisBlock();

        isOpen = wasEverOpened;
        if (isOpen) ApplyOpenStateImmediate();
    }

public override string GetPromptText()
    {
        if (isOpen) return "Close door";

        if (doorData == null) return "Open door";

        if (!wasEverOpened && doorData.RequiredKey != null)
            return $"Open with {doorData.RequiredKey.ItemName}";

        return string.IsNullOrWhiteSpace(doorData.OpenPrompt) ? "Open door" : doorData.OpenPrompt;
    }

public override string GetInfoText()
    {
        // A sequence lock is not a key the player is missing: whatever the door's data asks for,
        // it just says LOCKED (its lockedPrompt names a key, which reads as a hint to go find it).
        if (sequenceLocked) return "LOCKED";
        if (isOpen) return string.Empty;
        if (doorData == null) return string.Empty;
        if (wasEverOpened) return string.Empty;

        if (doorData.RequiredKey != null && InventoryManager.Exists &&
            !InventoryManager.Instance.HasItem(doorData.RequiredKey))
            return $"You need {doorData.RequiredKey.ItemName}";

        if (!string.IsNullOrWhiteSpace(doorData.RequiredCompletedPuzzleId) &&
            PuzzleStateManager.Exists &&
            !PuzzleStateManager.Instance.IsPuzzleCompleted(doorData.RequiredCompletedPuzzleId))
            return doorData.LockedPrompt;

        return string.Empty;
    }

protected override bool CanInteractInCloseRange()
    {
        if (isAnimating) return false;
        if (sequenceLocked) return false;

        // Free door: no data means no requirements ever.
        if (doorData == null) return true;

        // Closing is always allowed once the door is open.
        if (isOpen) return true;

        // Already unlocked at some point: re-opening does not re-check requirements.
        if (wasEverOpened) return true;

        // First open: enforce key + puzzle requirements. Without a manager the requirement cannot
        // be confirmed either way, so stay locked — a door that opens because progress could not
        // be checked would let the player walk past a puzzle entirely.
        if (doorData.RequiredKey != null &&
            (!InventoryManager.Exists || !InventoryManager.Instance.HasItem(doorData.RequiredKey)))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(doorData.RequiredCompletedPuzzleId) &&
            (!PuzzleStateManager.Exists ||
             !PuzzleStateManager.Instance.IsPuzzleCompleted(doorData.RequiredCompletedPuzzleId)))
        {
            return false;
        }

        return true;
    }

protected override void OnInteract()
    {
        if (isAnimating) return;
        if (isOpen) CloseDoor();
        else OpenDoor();
    }

public void OpenDoor()
    {
        if (isOpen || isAnimating) return;

        // Flip the unlocked flag BEFORE mutating anything the UI listens to (inventory, etc.).
        // Otherwise ConsumeItem below fires a prompt refresh while wasEverOpened is still false,
        // and GetInfoText briefly advertises "You need X" — even though the door is opening.
        bool firstUnlock = !wasEverOpened;
        wasEverOpened = true;

        // A lock that kept the Nemesis out is gone: give it the doorway back.
        if (firstUnlock) RefreshNemesisBlock();

        // Recorded BEFORE the key check below, which asks every door whether it is still locked
        // and must already count this one as open.
        if (doorData != null)
        {
            if (PuzzleStateManager.Exists)
                PuzzleStateManager.Instance.SetDoorOpened(lockId);
            else
                Debug.LogWarning($"[{nameof(DoorInteractable)}] No PuzzleStateManager — door " +
                                 $"'{doorData.DoorId}' opened but will not stay unlocked.", this);
        }

        // The key leaves the inventory only on the first unlock of its LAST locked door. Spending
        // it on the first of two stair doors left the second one locked for good.
        if (firstUnlock && doorData != null &&
            doorData.ConsumeKey && doorData.RequiredKey != null && InventoryManager.Exists &&
            !AnyOtherDoorStillNeeds(doorData.RequiredKey))
        {
            InventoryManager.Instance.ConsumeItem(doorData.RequiredKey);

            // Only when it really left the inventory: ConsumeItem refuses an item that is not
            // marked consumable, and announcing a key as used while it stays in the bag is the
            // exact confusion WIR-041 was about.
            if (!InventoryManager.Instance.HasItem(doorData.RequiredKey))
                InteractionEvents.RaiseGlobalMessage($"Used the {doorData.RequiredKey.ItemName}");
        }

        Vector3? openerPos = ResolvePlayerPosition();
        openedSign = ResolveOpenSign(openerPos);

        // Only sing the "unlocked" chime the first time a door that actually HAD a lock is
        // defeated. A door with no required key was never locked, so there is nothing to unlock,
        // and a re-open reuses the swing animation without touching the lock state either.
        // When it plays, the regular open sound is suppressed for this swing — the two clips
        // overlapping was the whole point of the report; the unlock chime already carries the
        // "the door just gave" moment on its own.
        bool playUnlockSound = firstUnlock && doorData != null && doorData.RequiredKey != null;
        if (playUnlockSound && AudioManager.Exists)
            AudioManager.Instance.PlaySFX("sfx_interaction_puerta_desbloqueada", transform.position);

        swing = StartCoroutine(AnimateOpen(suppressOpenSound: playUnlockSound));

        string logId = doorData != null ? doorData.DoorId : gameObject.name;
        Debug.Log($"Door opened: {logId} (openedSign={openedSign}, opener={(openerPos.HasValue ? openerPos.Value.ToString("F2") : "null")})", this);
    }

    public override void OnInteractAttemptBlocked()
    {
        // Fires when the player presses E while looking at a door whose CanInteract returned
        // false. Restrict the sound to the "actually locked" case: no data means no lock, a door
        // that is currently animating is only busy (not locked), and an already-unlocked door is
        // never gated behind requirements the player might not have met. A sequence lock is the
        // exception to all three: it locks any door, open or not, with or without data.
        if (!sequenceLocked)
        {
            if (doorData == null) return;
            if (isOpen || isAnimating) return;
            if (wasEverOpened) return;
        }
        if (!AudioManager.Exists) return;

        // Rate-limit: skip while the previous bump is still ringing. Length is looked up on the
        // AudioManager rather than cached on this door so a re-imported clip picks up its new
        // duration without every door prefab having to be re-saved.
        if (Time.unscaledTime < blockedSoundBusyUntil) return;

        AudioManager.Instance.PlaySFX("sfx_interaction_puerta_bloqueada", transform.position);
        float length = AudioManager.Instance.GetSoundLength("sfx_interaction_puerta_bloqueada");
        blockedSoundBusyUntil = Time.unscaledTime + length;
    }

    // ── Key bookkeeping ─────────────────────────────────────────────────────

    /// <summary>
    /// The DoorId plus where the door stands, to the decimetre. The root never moves (only the
    /// hinge swings), so the same door gets the same id on every load and checkpoint restore, and
    /// two doors sharing one SO_DoorData get different ones. A hierarchy path would also be unique,
    /// but it changes every time someone tidies the scene.
    /// </summary>
    private string BuildLockId()
    {
        if (doorData == null || string.IsNullOrWhiteSpace(doorData.DoorId)) return null;

        Vector3 p = transform.position;
        return $"{doorData.DoorId}@{Mathf.RoundToInt(p.x * 10f)},{Mathf.RoundToInt(p.y * 10f)}," +
               $"{Mathf.RoundToInt(p.z * 10f)}";
    }

    /// <summary>
    /// Whether any other door in the loaded scenes still asks for this key: never unlocked by the
    /// player. Inactive doors count — a door hidden until later in the level is still a use left.
    /// A door the Nemesis forced open does too, since forcing does not unlock it for the player.
    /// Doors in scenes that are not loaded cannot be seen from here.
    /// </summary>
    private bool AnyOtherDoorStillNeeds(SO_InventoryItem key)
    {
        DoorInteractable[] doors = FindObjectsByType<DoorInteractable>(FindObjectsInactive.Include);

        foreach (DoorInteractable door in doors)
        {
            if (door == this || door.doorData == null) continue;
            if (door.doorData.RequiredKey != key) continue;
            if (!door.wasEverOpened) return true;
        }

        return false;
    }

    // ── Opening by the Nemesis ──────────────────────────────────────────────

    /// <summary>
    /// Opens the door for the Nemesis. Deliberately does NOT go through <see cref="OpenDoor"/>.
    ///
    /// OpenDoor does the player's progress bookkeeping: it consumes the key from the inventory and
    /// marks the door as opened on the PuzzleStateManager, i.e. permanently. The Nemesis smashing
    /// a door open cannot spend the player's key or hand them a puzzle, so this only swings the
    /// leaf. For the player the door is still locked: if they close it again, it will ask for
    /// exactly what it asked for before.
    /// </summary>
    /// <returns>true if it started opening on this call.</returns>
    public bool TryOpenForNemesis()
    {
        if (!nemesisCanOpen) return false;

        // A sequence seal is absolute: see IsSequenceLocked.
        if (sequenceLocked) return false;

        // CLOSING IN ITS FACE: shoved back open from wherever the leaf is (playtest 27/09). The player
        // shutting a door on the Nemesis used to be a door it skipped while it swung — IsAnimating —
        // and by the time the swing ended the Nemesis was already walking through the leaf. Same side
        // as the swing that is closing it: the leaf is on that arc.
        if (IsClosing)
        {
            if (LockedForNemesis) return false;

            if (swing != null) StopCoroutine(swing);
            swing = StartCoroutine(AnimateReopen());

            string reopenedId = doorData != null ? doorData.DoorId : gameObject.name;
            Debug.Log($"[Nemesis] Door shoved back open: {reopenedId}", this);
            return true;
        }

        if (isOpen || isAnimating) return false;

        // A door that canNOT be forced stays shut until the player has unlocked it. Not the player's
        // CanInteractInCloseRange: that one opens the moment the player carries the key, and the
        // doorway would still be carved out of the Nemesis' paths (RefreshNemesisBlock).
        if (LockedForNemesis) return false;

        // Nemesis-side swing: same "away from whoever is opening" rule, but the reference is the
        // Nemesis itself, not the player. Falls back to the player if we cannot locate one.
        Vector3? nemesisOpenerPos = null;
        NemesisController nemesis = Object.FindAnyObjectByType<NemesisController>();
        if (nemesis != null) nemesisOpenerPos = nemesis.transform.position;
        else nemesisOpenerPos = ResolvePlayerPosition();
        openedSign = ResolveOpenSign(nemesisOpenerPos);
        swing = StartCoroutine(AnimateOpen(suppressOpenSound: false));

        string logId = doorData != null ? doorData.DoorId : gameObject.name;
        Debug.Log($"[Nemesis] Door forced open: {logId}", this);
        return true;
    }

public void CloseDoor()
    {
        if (!isOpen || isAnimating) return;

        swing = StartCoroutine(AnimateClose());

        string logId = doorData != null ? doorData.DoorId : gameObject.name;
        Debug.Log($"Door closed: {logId}");
    }

    /// <summary>
    /// Slams the door shut for a scripted sequence (the escape shuts every open door on the player
    /// at once): from wherever the leaf is — open, or mid-swing either way — to closed in
    /// <paramref name="seconds"/>, accelerating into the frame. A swing in progress is cut short.
    /// Plays the door's close sound unless <paramref name="soundId"/> names another one.
    ///
    /// It does not lock anything: a sequence seals the door with <see cref="SetSequenceLocked"/>.
    /// </summary>
    /// <returns>false when the door was already shut and still.</returns>
    public bool Slam(float seconds, string soundId = null)
    {
        if (!isOpen && !isAnimating) return false;

        if (swing != null) StopCoroutine(swing);
        swing = StartCoroutine(AnimateSlam(Mathf.Max(0.01f, seconds), soundId));

        string logId = doorData != null ? doorData.DoorId : gameObject.name;
        Debug.Log($"Door slammed: {logId}", this);
        return true;
    }


private IEnumerator AnimateOpen(bool suppressOpenSound)
    {
        // Emitted HERE and not in OpenDoor, because AnimateOpen is the single point both
        // routes pass through: the player's OpenDoor and the Nemesis's TryOpenForNemesis.
        // Hung off OpenDoor it would stay silent for the monster, which is the one case
        // the sound exists for.
        // suppressOpenSound is set by the player's first-unlock path, where the "puerta
        // desbloqueada" chime is playing already and stacking the open sound on top is what
        // the bug report was about.
        if (!suppressOpenSound)
            PlayDoorSound(doorData != null ? doorData.OpenSoundId : SO_DoorData.DefaultOpenSoundId);

        yield return AnimateHinge(hingeClosedLocalRot,
                                  hingeClosedLocalRot * Quaternion.Euler(0f, openAngle * openedSign, 0f));
        isOpen = true;
        InteractionEvents.RequestPromptRefresh();
    }

    /// <summary>From wherever a closing swing got to, back to fully open. See TryOpenForNemesis.
    /// </summary>
    private IEnumerator AnimateReopen()
    {
        PlayDoorSound(doorData != null ? doorData.OpenSoundId : SO_DoorData.DefaultOpenSoundId);

        Quaternion from = hinge != null ? hinge.localRotation : hingeClosedLocalRot;
        yield return AnimateHinge(from, hingeClosedLocalRot * Quaternion.Euler(0f, openAngle * openedSign, 0f));

        isOpen = true;
        swing = null;
        InteractionEvents.RequestPromptRefresh();
    }

private IEnumerator AnimateClose()
    {
        PlayDoorSound(doorData != null ? doorData.CloseSoundId : SO_DoorData.DefaultCloseSoundId);

        yield return AnimateHinge(hingeClosedLocalRot * Quaternion.Euler(0f, openAngle * openedSign, 0f),
                                  hingeClosedLocalRot);
        isOpen = false;
        InteractionEvents.RequestPromptRefresh();
    }

    private IEnumerator AnimateHinge(Quaternion from, Quaternion to)
    {
        isAnimating = true;

        float t = 0f;
        while (t < openDuration)
        {
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / openDuration));

            if (hinge != null)
                hinge.localRotation = Quaternion.Slerp(from, to, k);

            yield return null;
        }

        if (hinge != null) hinge.localRotation = to;

        isAnimating = false;
    }

    private IEnumerator AnimateSlam(float seconds, string soundId)
    {
        PlayDoorSound(!string.IsNullOrWhiteSpace(soundId) ? soundId
                    : doorData != null ? doorData.CloseSoundId : SO_DoorData.DefaultCloseSoundId);

        isAnimating = true;

        // From where the leaf IS, not from fully open: the slam may cut a swing in half.
        Quaternion from = hinge != null ? hinge.localRotation : hingeClosedLocalRot;

        float t = 0f;
        while (t < seconds)
        {
            t += Time.deltaTime;

            // Squared, not SmoothStep: it accelerates all the way into the frame and stops dead —
            // a slam, not a swing.
            float k = Mathf.Clamp01(t / seconds);
            k *= k;

            if (hinge != null)
                hinge.localRotation = Quaternion.Slerp(from, hingeClosedLocalRot, k);

            yield return null;
        }

        if (hinge != null) hinge.localRotation = hingeClosedLocalRot;

        isAnimating = false;
        isOpen = false;
        swing = null;
        InteractionEvents.RequestPromptRefresh();
    }


private void ApplyOpenStateImmediate()
    {
        if (hinge != null)
            hinge.localRotation = hingeClosedLocalRot * Quaternion.Euler(0f, openAngle * openedSign, 0f);
    }

    // Tries every source of the player's world position, in order of reliability, and returns
    // the first hit. Kept as a helper because scenes without the full player-registration flow
    // wired up (e.g. isolated test scenes) leave PlayerRegistry.CurrentTransform null, which
    // would silently fall back to the previous "always open the same way" behaviour.
    private Vector3? ResolvePlayerPosition()
    {
        Transform t = PlayerRegistry.CurrentTransform;
        if (t != null) return t.position;

        GameObject taggedPlayer = GameObject.FindGameObjectWithTag("Player");
        if (taggedPlayer != null) return taggedPlayer.transform.position;

        if (Camera.main != null) return Camera.main.transform.position;

        Debug.LogWarning($"[{nameof(DoorInteractable)}] '{name}' could not resolve a player " +
                         "position when opening — the leaf will swing in its default direction.", this);
        return null;
    }

    // Returns +1 or -1 so that rotating the leaf by openAngle * sign moves it AWAY from
    // openerWorldPos. Simulates both signs on a sample point taken from the RENDERED leaf mesh
    // (combined renderer bounds of the hinge's children), then picks whichever ends up further
    // away in the XZ plane. The renderer sample matters: several door prefabs put a bare child
    // Transform at the hinge origin and the mesh only exists deeper down — a naive first-child
    // read leaves the offset at zero and both signs tie, silently locking the door to +1.
    // Falls back to +1 (previous behaviour) when there is no renderer to sample or no opener.
    private float ResolveOpenSign(Vector3? openerWorldPos)
    {
        if (hinge == null || !openerWorldPos.HasValue) return 1f;

        Vector3 pivot = hinge.position;
        if (!TryGetLeafSample(out Vector3 leafSample)) return 1f;

        Vector3 offset = leafSample - pivot;
        // Rotate only in the horizontal plane; the leaf's vertical extent has no bearing on
        // which side of the door the player is on.
        offset.y = 0f;
        if (offset.sqrMagnitude < 1e-6f) return 1f;

        Vector3 axis = Vector3.up;

        Vector3 posEnd = pivot + Quaternion.AngleAxis(+openAngle, axis) * offset;
        Vector3 negEnd = pivot + Quaternion.AngleAxis(-openAngle, axis) * offset;

        Vector3 target = openerWorldPos.Value;
        target.y = 0f;
        posEnd.y = 0f;
        negEnd.y = 0f;

        float dPos = (posEnd - target).sqrMagnitude;
        float dNeg = (negEnd - target).sqrMagnitude;
        return dPos >= dNeg ? 1f : -1f;
    }

    // Finds a world-space point that actually sits inside the leaf's rendered volume: the
    // combined centre of every Renderer under the hinge. Bare-Transform children at the pivot
    // are ignored because they contribute no bounds.
    private bool TryGetLeafSample(out Vector3 sample)
    {
        sample = default;

        Renderer[] renderers = hinge.GetComponentsInChildren<Renderer>(includeInactive: false);
        if (renderers == null || renderers.Length == 0) return false;

        Bounds combined = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) combined.Encapsulate(renderers[i].bounds);

        sample = combined.center;
        return true;
    }

private void CacheClosedRotation()
    {
        // Identity and not default(Quaternion): the implicit default is (0,0,0,0), which is not a
        // rotation at all. It only ever mattered when the hinge was missing, and there the door
        // failed silently anyway — but leaving an invalid quaternion around is the kind of thing
        // that produces an unexplainable NaN three systems away.
        hingeClosedLocalRot = Quaternion.identity;

        if (hinge == null)
        {
            // Loud, because the failure it causes is completely mute: every open request succeeds,
            // logs that it opened, flips isOpen — and nothing moves on screen. Chasing that from
            // the symptom costs far more than this line.
            Debug.LogError($"[{nameof(DoorInteractable)}] '{name}' has no hinge assigned. It will " +
                           "report itself as opening and nothing will actually move. Assign the " +
                           "pivot transform the leaf swings around.", this);
            return;
        }

        hingeClosedLocalRot = hinge.localRotation;

        if (hinge.childCount == 0)
        {
            Debug.LogWarning($"[{nameof(DoorInteractable)}] '{name}': the hinge '{hinge.name}' has " +
                             "no children, so rotating it moves nothing visible. The leaf meshes " +
                             "have to be children of the hinge, not siblings of it.", this);
        }
    }    public override bool IsRepeatable()
    {
        return true;
    }

    // ── NavMesh carving ─────────────────────────────────────────────────────

    /// <summary>
    /// Gives the swinging leaf a <see cref="NavMeshObstacle"/> with Carve, unless it already has
    /// one or this is switched off.
    ///
    /// <b>Why this is needed at all:</b> a NavMeshAgent ignores physics colliders completely — it
    /// obeys only the NavMesh and NavMeshObstacles. The leaf's solid collider lives on layer 0
    /// (Default), which the scene's NavMeshSurface deliberately excludes from its bake (that is
    /// what keeps ceilings from baking as walkable roofs), so door geometry contributes nothing to
    /// the NavMesh. The result is a NavMesh that runs straight through every doorway as if no door
    /// existed, and a Nemesis that walks through the closed panel instead of opening it.
    ///
    /// <b>Why an obstacle and not baked geometry:</b> the bake is static. Moving the leaf onto a
    /// baked layer would make the CLOSED door block correctly and leave the OPEN door blocking
    /// just as hard. A carving obstacle moves with the panel: closed it covers the doorway, open
    /// it carves to one side and frees the passage.
    ///
    /// <b>Why in code and not in the prefab:</b> same reason the Nemesis auto-adds its sibling
    /// components — no existing prefab or scene instance has to be re-saved, and the ~110 door
    /// instances already placed pick it up on load. A door that was given one by hand keeps it:
    /// this only ever ADDS a missing component, never reconfigures an existing one.
    /// </summary>
    private void EnsureNavMeshObstacle()
    {
        if (!autoCarveNavMesh || hinge == null) return;

        // Already carved by hand ANYWHERE on this door — leave it exactly as authored.
        // Searched from the door ROOT and not from the hinge on purpose: an obstacle placed
        // by hand may sit anywhere on the door, and a hinge-only check would miss one on
        // the root and give that door a second, competing carve.
        if (GetComponentInChildren<NavMeshObstacle>(includeInactive: true) != null) return;

        // The obstacle goes on whatever carries the leaf's SOLID collider, so it inherits that
        // object's rotation for free: it is a child of the hinge, so it swings with the door.
        // Triggers are skipped on purpose — the door's interaction volume wraps the whole doorway
        // and carving THAT would seal the opening permanently.
        BoxCollider leaf = FindLeafCollider();
        if (leaf == null)
        {
            Debug.LogWarning($"[{nameof(DoorInteractable)}] '{name}': no solid BoxCollider found " +
                             "under the hinge, so no NavMeshObstacle could be sized automatically. " +
                             "The Nemesis will path straight through this door. Add one by hand, " +
                             "or turn off Auto Carve Nav Mesh to silence this.", this);
            return;
        }

        NavMeshObstacle obstacle = leaf.gameObject.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Box;

        // Taken from the collider on the SAME GameObject, so centre and size are already in the
        // right local space and need no conversion.
        obstacle.center = leaf.center;
        obstacle.size = leaf.size;

        // Carve ONLY on doors the Nemesis can never open. On a door it can open, carving deletes
        // the doorway from the NavMesh while the door is closed, so no path ever goes through it,
        // desiredVelocity never points at it, NemesisDoorUser never finds it — and the monster
        // treats every closed door as a wall. Non-carving, the obstacle stays in the doorway for
        // local avoidance and the door gets opened on approach. That is exactly how the
        // hand-authored obstacle on DoorWood was set up (Carve off), which is why the Nemesis
        // crossed those and stopped crossing once DoorMetalRed (no obstacle) replaced them.
        obstacle.carving = !nemesisCanOpen;

        // Only re-carve once the panel has come to rest. Carving every frame of a 0.6s swing is
        // the expensive way to get the same answer, and it forces a NavMesh update while the agent
        // is mid-path through the doorway.
        obstacle.carveOnlyStationary = true;
    }

    // The obstacle that makes this door a wall for the Nemesis while it may not open it, and what
    // that obstacle was doing before it was taken for that (see RefreshNemesisBlock).
    private NavMeshObstacle blockObstacle;
    private bool blockObstacleCreated;
    private bool blockObstacleWasCarving;
    private bool blockObstacleWasEnabled;

    /// <summary>
    /// Carves the doorway out of the NavMesh while the Nemesis may not open this door — sealed by a
    /// sequence, Nemesis Can Open off, or locked and not forceable (<see cref="LockedForNemesis"/>)
    /// — and gives it back when that ends (playtest 27/09; the lock case 15/11).
    ///
    /// WHY: a door the Nemesis cannot open has to be a wall for its paths, or it walks through the
    /// leaf. The auto obstacle above only carves for Nemesis Can Open off, it is fixed at Awake, and a
    /// door with Auto Carve Nav Mesh off (DoorMetalRed and its variants: most of Zona1) has no obstacle
    /// at all — so every door the escape seals was a closed leaf with a walkable doorway behind it.
    /// A door the Nemesis CAN open is left alone: carving it would erase the doorway from its paths
    /// and it would never walk up to open it (see EnsureNavMeshObstacle).
    ///
    /// Takes the door's existing obstacle when it has one, and adds one sized on the leaf collider
    /// when it does not — even with Auto Carve Nav Mesh off, since that switch is about the
    /// avoidance-only obstacle on doors it opens. Carves the leaf wherever it is, open or shut, like
    /// the Nemesis Can Open off case always did: shut, that is the doorway.
    /// </summary>
    private void RefreshNemesisBlock()
    {
        bool carvedBefore = IsCarvingForNemesis;
        ApplyNemesisBlock();
        if (IsCarvingForNemesis != carvedBefore) NemesisBlockChanged?.Invoke(this);
    }

    /// <summary>
    /// A door started or stopped carving its doorway out of the Nemesis's NavMesh (sealed, unlocked
    /// for the first time, a sequence lock lifted). What the Nemesis can reach changed with it:
    /// NemesisController rebuilds its route graph's islands from this (03/12), which before only
    /// happened when a route unlocked.
    /// </summary>
    public static event System.Action<DoorInteractable> NemesisBlockChanged;

    /// <summary>Domain reload may be disabled: drops the listeners of a previous run.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => NemesisBlockChanged = null;

    private bool IsCarvingForNemesis => blockObstacle != null && blockObstacle.enabled && blockObstacle.carving;

    private void ApplyNemesisBlock()
    {
        bool block = sequenceLocked || !nemesisCanOpen || LockedForNemesis;

        if (block)
        {
            if (blockObstacle == null && !TryTakeBlockObstacle()) return;

            blockObstacle.enabled = true;
            blockObstacle.carving = true;
            blockObstacle.carveOnlyStationary = true;
            return;
        }

        if (blockObstacle == null) return;

        if (blockObstacleCreated)
        {
            blockObstacle.enabled = false;
        }
        else
        {
            blockObstacle.carving = blockObstacleWasCarving;
            blockObstacle.enabled = blockObstacleWasEnabled;
        }
    }

    private bool TryTakeBlockObstacle()
    {
        if (hinge == null) return false;

        NavMeshObstacle existing = GetComponentInChildren<NavMeshObstacle>(includeInactive: true);
        if (existing != null)
        {
            blockObstacle = existing;
            blockObstacleCreated = false;
            blockObstacleWasCarving = existing.carving;
            blockObstacleWasEnabled = existing.enabled;
            return true;
        }

        BoxCollider leaf = FindLeafCollider();
        if (leaf == null) return false;

        blockObstacle = leaf.gameObject.AddComponent<NavMeshObstacle>();
        blockObstacle.shape = NavMeshObstacleShape.Box;
        blockObstacle.center = leaf.center;
        blockObstacle.size = leaf.size;
        blockObstacleCreated = true;
        return true;
    }

    /// <summary>
    /// The first non-trigger BoxCollider under the hinge — the panel the player physically bumps
    /// into. Restricted to BoxCollider because that is the only shape whose centre and size map
    /// onto a NavMeshObstacle without approximating it.
    /// </summary>
    private BoxCollider FindLeafCollider()
    {
        BoxCollider[] colliders = hinge.GetComponentsInChildren<BoxCollider>(includeInactive: true);

        foreach (BoxCollider candidate in colliders)
        {
            if (!candidate.isTrigger) return candidate;
        }

        return null;
    }

    /// <summary>
    /// Plays a door sound at the door's own position, so it is 3D and the player can tell which
    /// door and which direction.
    ///
    /// Silent when the id is blank or the AudioManager has no such sound: a door with no clip
    /// authored yet must still open. The audio is looked up by id through the manager rather than
    /// cached on this component so a re-imported clip is picked up without touching the prefab —
    /// the same reasoning as the locked-door sound above.
    /// </summary>
    private void PlayDoorSound(string soundId)
    {
        if (string.IsNullOrWhiteSpace(soundId) || !AudioManager.Exists) return;

        AudioManager.Instance.PlaySFX(soundId, transform.position);
    }
}
