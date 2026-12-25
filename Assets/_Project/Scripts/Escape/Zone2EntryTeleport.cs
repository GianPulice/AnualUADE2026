using System;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// Zona 2's way in: puts the player on <see cref="target"/>, standing, facing its forward, with
/// their camera behind them and control in their hands. Its one job. Two callers, one path
/// (<see cref="TeleportNow"/>):
///
///   The escape's end   while this is enabled with <see cref="continueAfterEscape"/> on, the escape's
///                      last shot (the gate slamming in the Nemesis's face) no longer ends in the
///                      win screen: <see cref="EscapeSequenceDirector"/> gives back everything the
///                      ending held (the shot, the fog, the player, the module clock, the sirens)
///                      and calls this instead. Disable the component, or switch that box off, and
///                      the win screen comes back exactly as before.
///   F6                 the <c>DevLevelKeys</c> debug key, any time in Play (editor and dev builds).
///
/// The respawn point: the arrival activates Zona 2's own <see cref="Checkpoint"/> explicitly
/// (<see cref="arrivalCheckpoint"/>, or else the checkpoint whose trigger collider holds the target),
/// so a capture in Zona 2 sends the player back to Zona 2. It used to rely on that trigger firing on
/// the teleport frame alone; without it the respawn was the last Zona 1 checkpoint, with the puzzles
/// rolled back to its snapshot.
///
/// What it does NOT do, on purpose: wake or move the Nemesis (the ending leaves it parked against
/// the gate in Zona 1, its FSM off), open or lock anything, or fade the screen (the escape cuts hard
/// everywhere, and so does this).
///
/// If the escape's end cannot move the player (no player registered, or still being captured), the
/// run is not left in the sealed corridor behind the gate with nothing said: the error is logged and
/// the win goes up the way it did before this handover existed (<see cref="GameResultManager.ReportWin"/>;
/// the handover has already taken the escape's presenter off, so it commits at once).
///
/// Refuses, with a warning, while the player is inside a hiding spot or being captured: those own
/// the body and the camera, and a teleport under them leaves both in a state nothing undoes.
///
/// The save point of the level it starts (<see cref="saveLevel"/>): arriving through the escape's end
/// (never F6) saves the run into its slot, inventory and ledger included (<see cref="SaveGame.ReachLevel"/>),
/// and a run loaded from that save starts with the player put here, on the same path.
///
/// SETUP: on <c>Zona_2_Spawnpoint</c> (target empty = this transform), its blue arrow pointing where
/// the player should face on arrival, standing on the floor of Zona 2.
/// </summary>
[DisallowMultipleComponent]
public class Zone2EntryTeleport : MonoBehaviour
{
    [Tooltip("Where the player appears, facing this transform's Z axis (the blue arrow). Only the " +
             "horizontal turn counts. Empty = this object.")]
    [SerializeField] private Transform target;

    [Tooltip("On: when the escape's final cinematic ends (the gate slamming down) the player is " +
             "brought here instead of the win screen. Off: the win screen as always (F6 still " +
             "works). Read when the component is enabled.")]
    [SerializeField] private bool continueAfterEscape = true;

    [Header("Checkpoint")]
    [Tooltip("The checkpoint the arrival activates (Zona 2's respawn). Empty = the checkpoint whose " +
             "trigger collider holds the target, found at arrival. Activated explicitly, not left " +
             "to the trigger: a teleport does not always fire OnTriggerEnter on its frame.")]
    [SerializeField] private Checkpoint arrivalCheckpoint;

    [Header("Save")]
    [Tooltip("The level this entry starts. Arriving through the escape's end saves the run into its " +
             "slot (the inventory travels with the player); loading that save puts the player here. " +
             "Empty = no save.")]
    [SerializeField] private SO_SaveLevel saveLevel;

    [Header("Ledger")]
    [Tooltip("The zone this entry leads to: LEDGER.EXE discovers it when the player is put here " +
             "(escape's end, a loaded run or F6). The zone's own ZoneEntryTrigger covers any other way in.")]
    [SerializeField] private SO_ZoneDefinition destinationZone;

    // How long a loaded run waits for the player to register before giving up on the spawn.
    private const float LoadSpawnTimeoutSeconds = 10f;

    private Action continueRun;

    /// <summary>Where the player lands: <see cref="target"/>, or this transform when it is empty.</summary>
    public Transform Target => target != null ? target : transform;

    private void Awake() => continueRun = HandleEscapeEnded;

    /// <summary>
    /// A run loaded from this level's save: put the player here. The managers were restored before
    /// the scene loaded (<see cref="SaveGame.ApplyLoadedRun"/>), so only the body is left to place.
    /// A frame after the player's own Start, the same reason NemesisZoneWake waits one: whatever the
    /// player sets up on Start must not undo the move. The loading screen still covers it.
    /// </summary>
    private System.Collections.IEnumerator Start()
    {
        if (saveLevel == null || !SaveGame.HasPendingSpawn(saveLevel.LevelId)) yield break;

        float waited = 0f;
        while (!PlayerRegistry.HasPlayer && waited < LoadSpawnTimeoutSeconds)
        {
            yield return null;
            waited += Time.unscaledDeltaTime;
        }

        yield return null;

        if (!SaveGame.TryConsumePendingSpawn(saveLevel.LevelId)) yield break;

        if (TeleportNow())
            Debug.Log($"[{nameof(Zone2EntryTeleport)}] Loaded run: the player starts at '{Target.name}'.", this);
        else
            Debug.LogError($"[{nameof(Zone2EntryTeleport)}] Loaded run, but the player could not be moved " +
                           $"to '{Target.name}'.", this);
    }

    // Enabled-scoped like GameResultManager.GameOverPresenter's owner, and not Awake/OnDestroy like a
    // static event: this is a slot that changes how the run ends, and a disabled component must not
    // keep the win screen away.
    private void OnEnable()
    {
        if (continueAfterEscape) EscapeSequenceDirector.ContinuePastEnding = continueRun;
    }

    private void OnDisable()
    {
        if (EscapeSequenceDirector.ContinuePastEnding == continueRun)
            EscapeSequenceDirector.ContinuePastEnding = null;
    }

    private void HandleEscapeEnded()
    {
        if (TeleportNow())
        {
            Debug.Log($"[{nameof(Zone2EntryTeleport)}] The escape is over: the player is at " +
                      $"'{Target.name}'.", this);

            // Only on the real path, never F6: the run has genuinely reached the next level.
            if (saveLevel != null) SaveGame.ReachLevel(saveLevel);
        }
        else
        {
            // Behind the gate there is nothing but a sealed corridor: rather than leave the player
            // there, the run ends the way it did before the handover, on the win screen.
            Debug.LogError($"[{nameof(Zone2EntryTeleport)}] The escape is over but the player could not " +
                           $"be moved to '{Target.name}': falling back to the win screen.", this);

            float time = ModuleManager.Exists ? ModuleManager.Instance.SessionTime : 0f;
            int resolved = ModuleManager.Exists ? ModuleManager.Instance.GetResolvedCount() : 0;
            GameResultManager.ReportWin(time, resolved);
        }
    }

    /// <summary>
    /// Puts the player on <see cref="Target"/> now: the body there and turned to its yaw, momentum
    /// dropped (<see cref="PlayerStateManager.TeleportTo"/>, the checkpoint respawn's own path), the
    /// look camera behind them at the rig's resting height, snapped rather than swung across the map.
    /// </summary>
    /// <returns>false when there is no player, or it is hidden or being captured (logged).</returns>
    public bool TeleportNow()
    {
        if (!TeleportPlayer(Target, this)) return false;
        ActivateArrivalCheckpoint();
        LedgerModel.Discover(destinationZone);
        return true;
    }

    /// <summary>
    /// Makes Zona 2's checkpoint the active one, now: the assigned one, else the checkpoint whose
    /// trigger collider holds the target. A checkpoint activates once only, so an arrival after the
    /// trigger already fired (or a second F6) changes nothing. Warned when there is none: a capture
    /// would then send the player back to the last Zona 1 checkpoint.
    /// </summary>
    private void ActivateArrivalCheckpoint()
    {
        Checkpoint checkpoint = arrivalCheckpoint != null ? arrivalCheckpoint : FindCheckpointAround(Target.position);
        if (checkpoint == null)
        {
            Debug.LogWarning($"[{nameof(Zone2EntryTeleport)}] No checkpoint assigned or around " +
                             $"'{Target.name}': a capture here respawns at the last active checkpoint.", this);
            return;
        }

        checkpoint.Activate();
    }

    /// <summary>The checkpoint whose enabled trigger collider holds <paramref name="point"/> (lifted to
    /// the capsule's middle, so a box resting on the floor counts), or null.</summary>
    private static Checkpoint FindCheckpointAround(Vector3 point)
    {
        Vector3 probe = point + Vector3.up * 0.9f;
        foreach (Checkpoint candidate in FindObjectsByType<Checkpoint>(FindObjectsInactive.Exclude))
        {
            if (!candidate.TryGetComponent(out Collider col) || !col.enabled || !col.isTrigger) continue;
            if (col.bounds.Contains(probe)) return candidate;
        }

        return null;
    }

    /// <summary>
    /// The teleport itself, for any destination: the same refusals, body move and camera cut as
    /// <see cref="TeleportNow"/>. Public for the debug key that drops the player in Zona 2's hub
    /// (<c>DevLevelKeys</c>, F1), so that key shows what this path does and is not a copy of it.
    /// </summary>
    /// <returns>false when there is no player, or it is hidden or being captured (logged).</returns>
    public static bool TeleportPlayer(Transform destination, UnityEngine.Object context)
    {
        PlayerStateManager player = PlayerRegistry.Current;
        if (player == null)
        {
            Debug.LogWarning($"[{nameof(Zone2EntryTeleport)}] No player registered: nothing to move.", context);
            return false;
        }

        bool inHidingSpot = player.CurrentHidingSpot != null;
        if (inHidingSpot || player.IsRecoveringFromCapture)
        {
            Debug.LogWarning($"[{nameof(Zone2EntryTeleport)}] The player is " +
                             (inHidingSpot ? "inside a hiding spot" : "being captured") +
                             ": not moved. Try again once they have control.", context);
            return false;
        }

        float yaw = destination.eulerAngles.y;

        // Yaw only: a spawn marker tilted by accident must not lay the capsule over.
        player.TeleportTo(destination.position, Quaternion.Euler(0f, yaw, 0f));
        PlaceCameraBehind(yaw);
        return true;
    }

    /// <summary>The look camera behind the player, along <paramref name="yaw"/>, at the height the rig
    /// rests at, and told to forget where it was: a cut, not a swing across the level. Public for the
    /// other teleport that needs the same cut (<see cref="NemesisTestArea"/>).</summary>
    public static void PlaceCameraBehind(float yaw)
    {
        PlayerCameraController look = FindAnyObjectByType<PlayerCameraController>();
        if (look == null) return;

        look.FaceYaw(yaw);

        CinemachineOrbitalFollow orbital = look.GetComponent<CinemachineOrbitalFollow>();
        if (orbital != null)
            orbital.VerticalAxis.Value = orbital.VerticalAxis.ClampValue(orbital.VerticalAxis.Center);

        CinemachineCamera cam = look.GetComponent<CinemachineCamera>();
        if (cam != null) cam.PreviousStateIsValid = false;
    }

    private void OnDrawGizmos()
    {
        Transform point = Target;

        Gizmos.color = new Color(0.25f, 0.6f, 1f, 0.9f);
        Gizmos.DrawWireSphere(point.position + Vector3.up * 0.9f, 0.35f);
        Gizmos.DrawLine(point.position, point.position + Vector3.up * 1.8f);

        Vector3 forward = point.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude > 0.0001f)
            Gizmos.DrawRay(point.position + Vector3.up * 0.9f, forward.normalized * 1.2f);
    }
}
