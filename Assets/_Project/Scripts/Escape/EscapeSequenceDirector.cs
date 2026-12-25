using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;

/// <summary>
/// Runs the escape sequence from the third core to the gate. It is the conductor and nothing else:
/// it decides WHEN each piece starts, and every piece does its own work (<see cref="EscapeFogCycle"/>,
/// <see cref="EscapeAlarmLights"/>, <see cref="NemesisCinematicActor"/>,
/// <see cref="NemesisEscapePursuit"/>, <see cref="EscapeShotCamera"/>,
/// <see cref="EscapeChaseRestart"/>, <see cref="EscapeGateSlam"/>, <see cref="EscapeAudio"/>,
/// <see cref="EscapeCorridorLock"/>).
///
///   Armed      the hub puzzle (the three cores) completes. Nothing cuts: the player keeps playing.
///              The hub's other exits shut and lock, so the centre door is the only way out. The
///              cores are left as they are (green): nothing on the sockets changes.
///   Slam       a few steps out into the corridor (the Stage's reveal trigger, and clear of the
///              centre door's swing): hard cut to the wide shot, and every open door slams shut on
///              the same frame — the centre door behind the player too, there is no going back —
///              and every door locks. The dense fog rolls in. The Nemesis is put at the far end of
///              the corridor with its eyes shut. A fixed hold of silence.
///   Reveal     the same shot pans round to the far end of the corridor; cut to the detail of the
///              Nemesis's eyes opening in the dark (the fog eats the body), flaring up to the
///              config's power and easing back to normal before the shot ends; cut to the wide shot
///              over the player's shoulder as it charges, and once it has covered a few metres,
///              cut to the player's own view, looking at it: control comes back and the chase is on.
///   Escape     gameplay (Pasos 4-7): the corridor's lamps turn into sirens, red and amber taking
///              turns, the alarm sounds, the fog expands and contracts, the Nemesis chases the whole
///              way. A capture is a game over, or, per the config, starts the chase over from
///              Player_Spot.
///   Ending     crossing the level's WinTrigger, past the gate, plays the last shots before the
///              win, on the gate's security camera, a few seconds BEHIND the player: the scene is
///              rewound, the player is put back a few metres before the gate and runs through it
///              with the Nemesis on their heels, and the gate slams down right behind them, in the
///              Nemesis's face, in a burst of dust; the Nemesis is left stuck on the corridor side.
///              The director is the <see cref="IWinPresenter"/> for as long as the chase lasts.
///
/// Every cinematic can be cut with the config's skip key, and a skip lands in the state the
/// cinematic ends in: the slam and the reveal hand over with the doors locked, the Nemesis where
/// its charge would have taken it (never nearer) and the player looking at it; the ending shuts
/// the gate.
///
/// The test key (<see cref="StartForTest"/>) puts the player inside the hub, in front of the
/// centre door, and arms the escape as if the last core had just gone in.
///
/// What is NOT covered: resuming the escape from a saved game (if the trigger puzzle is already
/// complete when the scene loads, nothing plays), and the floor / wall fluid marks of the path
/// (art).
///
/// SETUP: everything hangs off the EscapeSequence object in Zona1 (its Stage, Cameras and Route
/// children, GateDust). The hub's other exits are found at runtime around the trigger puzzle's
/// sockets rather than listed: a list can go stale.
/// </summary>
public class EscapeSequenceDirector : MonoBehaviour, IWinPresenter
{
    /// <summary>The scene objects the escape acts on. The config says WHAT happens and when; these
    /// say WHERE.</summary>
    [Serializable]
    public class Stage
    {
        [Header("Player")]
        [Tooltip("Donde vuelve a arrancar la persecución si el Nemesis te agarra (con Restart " +
                 "Chase), mirando hacia el portón. Parado en la línea del medio del pasillo: " +
                 "también marca dónde está esa línea.")]
        public Transform playerSpot;

        [Tooltip("Donde queda el jugador en el plano del portazo (ver 'Snap Player To Mark' en el " +
                 "config): en el pasillo, pasando la puerta del centro y fuera del barrido de su " +
                 "hoja. Vacío = queda donde estaba.")]
        public Transform playerCorridorMark;

        [Tooltip("El checkpoint del reinicio (con Restart Chase): un Checkpoint en Player_Spot que " +
                 "no se activa solo (modo Puzzle Completed, sin puzzles). El director lo activa al " +
                 "arrancar la persecución.")]
        public Checkpoint chaseCheckpoint;

        [Tooltip("La puerta del centro: la única salida del hub después del último núcleo. Se " +
                 "cierra de golpe y se traba atrás del jugador cuando sale al pasillo (no hay " +
                 "vuelta a la zona segura). NO va en la lista de EscapeCorridorLock.")]
        public DoorInteractable safeDoor;

        [Tooltip("La zona del pasillo, pasando la puerta del centro, que dispara la cinemática. " +
                 "Arranca apenas el jugador, ya adentro, está fuera del barrido de la hoja de la " +
                 "puerta (que se cierra de golpe atrás suyo).")]
        public EscapeRevealTrigger revealTrigger;

        [Tooltip("El portón del final del pasillo. Se abre durante la persecución y termina justo " +
                 "cuando llegarías corriendo (ver 'End Gate Slack Seconds' en el config), y cae de " +
                 "golpe en el plano final. Necesita 'Opens On Puzzle Completed' apagado, o su puzzle " +
                 "lo abre antes.")]
        public PuzzleGate endGate;

        [Header("Nemesis")]
        [Tooltip("Al fondo del pasillo, en la oscuridad, mirando hacia el jugador: acá lo pone el " +
                 "portazo, y de acá arranca la carga.")]
        public Transform nemesisCorridorEnd;

        [Tooltip("Donde vuelve a arrancar si te agarró (con Restart Chase): detrás de Player_Spot, " +
                 "a la distancia a la que empieza la persecución.")]
        public Transform nemesisApproachStart;

        [Header("Nemesis (final)")]
        [Tooltip("Donde queda trabado: pegado al portón, del lado del pasillo. De acá para atrás se " +
                 "calcula desde dónde tiene que arrancar para llegar justo cuando el portón toca " +
                 "el piso.")]
        public Transform nemesisGateStop;
    }

    [SerializeField] private SO_EscapeSequenceConfig config;

    [Tooltip("What follows the last shot: the To Be Continued screen or Zona 2. Empty = whatever " +
             "ContinuePastEnding says (Zona 2 with a Zone2EntryTeleport enabled, else the win).")]
    [SerializeField] private SO_EscapeEndingConfig endingConfig;

    [Header("Cinematic cameras")]
    [Tooltip("El plano general del portazo, en el pasillo: el jugador y la puerta del centro " +
             "cerrándose detrás. Después gira (paneo) hacia el fondo del pasillo. Se ubica a mano " +
             "en la escena; el sentido del giro está en el config.")]
    [SerializeField] private EscapeShotCamera slamShot;

    [Tooltip("El detalle de los ojos del Nemesis: teleobjetivo (FOV chico) a unos metros, para que " +
             "la niebla se coma el cuerpo y queden sólo los ojos. Vacío = se saltea.")]
    [SerializeField] private EscapeShotCamera eyesShot;

    [Tooltip("El plano general de la carga: sobre el hombro del jugador, mirando al fondo del " +
             "pasillo. Vacío = la carga sigue en el plano que esté al aire.")]
    [SerializeField] private EscapeShotCamera chargeShot;

    [Tooltip("El plano final: el portón desde el lado del pasillo, cerca, así la niebla del plano " +
             "(config) no deja ver nada del otro lado. El jugador no se ve (queda oculto).")]
    [SerializeField] private EscapeShotCamera gateShot;

    [Tooltip("El plano medio del Nemesis frente al portón cerrado, entre el polvo. Vacío = queda " +
             "el plano del portón.")]
    [SerializeField] private EscapeShotCamera dustShot;

    [Header("Scene pieces")]
    [SerializeField] private Stage stage = new Stage();
    [SerializeField] private EscapeFogCycle fogCycle;

    [Tooltip("Las sirenas del pasillo: rojo y ámbar alternando desde que vuelve el control hasta " +
             "el final del escape. Se ven a través de la niebla.")]
    [SerializeField] private EscapeAlarmLights alarmLights;
    [SerializeField] private EscapeAudio escapeAudio;
    [SerializeField] private EscapeCorridorLock corridorLock;
    [SerializeField] private NemesisCinematicActor actor;
    [SerializeField] private NemesisEscapePursuit pursuit;

    [Tooltip("Hace correr al jugador en el final (el rebobinado del portón). Vacío = se busca en este " +
             "objeto, y si no está se agrega solo.")]
    [SerializeField] private PlayerCinematicRunner playerRunner;

    [Tooltip("Qué pasa si el Nemesis te agarra en la persecución: game over o reinicio desde " +
             "Player_Spot (lo elige el config).")]
    [FormerlySerializedAs("captureGameOver")]
    [SerializeField] private EscapeChaseRestart chaseRestart;

    [Tooltip("El portón cayendo en el plano final, con su polvo.")]
    [SerializeField] private EscapeGateSlam gateSlam;

    [Tooltip("Los tres sockets de los núcleos. Vacío = se buscan solos en la escena. Sólo se usan " +
             "para ubicar el hub (sus otras salidas): no se tocan.")]
    [SerializeField] private SocketInteractable[] sockets = new SocketInteractable[0];

    [Header("Gate trigger")]
    [Tooltip("Se dispara cuando el jugador llega a la última puerta del recorrido (el portón). No " +
             "termina nada: el Nemesis sigue persiguiendo hasta el WinTrigger. Colgale acá lo que " +
             "quieras.")]
    [SerializeField] private UnityEvent onGateReached = new UnityEvent();

    /// <summary>The player reached the last door of the route (the gate).</summary>
    public event Action GateReached;

    /// <summary>
    /// Carries the run on past the ending instead of the win screen (today:
    /// <see cref="Zone2EntryTeleport"/>, which takes the player on to Zona 2). Set by that component
    /// while it is enabled. Called once, when the ending's last shot is over and everything the
    /// ending held has been given back (<see cref="HandOverPastEnding"/>). Null = the win, as before.
    /// </summary>
    public static Action ContinuePastEnding { get; set; }

    private enum Phase { Idle, Armed, Reveal, Escape, Ending, Done }

    private Phase phase = Phase.Idle;
    private bool skipRequested;

    // The player has been in the reveal trigger; the slam waits only for them to be clear of the
    // centre door's swing, wherever they walked on to.
    private bool revealArmed;

    // Clearance kept between the player and the centre door's leaf as it slams: the capsule, and
    // some air.
    private const float SwingClearance = 0.45f;

    // Where the test key puts the player: inside the hub, this far from the centre door.
    private const float TestStartDistance = 1.8f;

    // How far past the centre door's closed leaf (its wall line) the player must be to count as out
    // in the corridor: about a capsule. A player hugging the corridor's near wall still counts.
    private const float CorridorSideMargin = 0.3f;

    // The height the pan aims at the Nemesis: its eyes, not its feet.
    private const float NemesisEyeHeight = 1.7f;

    // The hub's other exits: every door this close to the trigger puzzle's sockets, on their floor,
    // other than the centre door. Sealed when the last core goes in, so the centre door is the
    // only way out.
    private const float HubExitRadius = 12f;
    private const float HubSameFloor = 2.5f;
    private readonly List<DoorInteractable> hubExits = new List<DoorInteractable>();
    private bool hubExitsSealed;

    // The test key pressed while a capture is being resolved: run once it is over (see StartForTest).
    private bool testStartPending;

    private PlayerStateManager lockedPlayer;
    private CancellationTokenSource endGateCts;
    private CancellationTokenSource sequenceCts;

    private CinemachineBrain brain;
    private CinemachineBlendDefinition previousBlend;
    private bool brainOverridden;
    private Coroutine blendRestore;

    private VisionRangeController fogCentre;
    private Transform fogCentreTarget;

    // A shot's own fog (the config's reveal or gate one), while it is on the stack.
    private VisionRangeController shotFogController;
    private SO_VisionFogConfig shotFogPushed;

    // The centre door's doorway, measured on the scene's closed door: the open leaf would drag the
    // bounds out into the corridor.
    private Vector3 safeDoorCentre;

    // And where its leaf pivots and how far it reaches, for the swing check. Both hold for the
    // door open or shut: the leaf turns about the hinge.
    private Vector3 safeDoorHinge;
    private float safeDoorReach;

    private bool moduleTicksPaused;

    /// <summary>A cinematic of the escape is on screen (from the slam to the handover, or the
    /// ending).</summary>
    public bool IsPlaying => phase == Phase.Reveal || phase == Phase.Ending;

    /// <summary>The escape is under way: from the slam, through the chase, to the end of the ending.</summary>
    public bool IsRunning => phase == Phase.Reveal || phase == Phase.Escape || phase == Phase.Ending;

    // ── Lifecycle ───────────────────────────────────────────────────────────

    // Static events: subscribed in Awake and released in OnDestroy, like the rest of the project.
    private void Awake()
    {
        PuzzleStateManager.OnPuzzleCompleted += HandlePuzzleCompleted;
        GameResultManager.OnGameResult += HandleGameResult;

        if (chaseRestart != null)
        {
            chaseRestart.Respawned += HandleChaseRespawned;
            chaseRestart.NemesisFreed += HandleChaseNemesisFreed;
            chaseRestart.ControlRegained += HandleChaseControlRegained;
        }
    }

    private void OnDestroy()
    {
        PuzzleStateManager.OnPuzzleCompleted -= HandlePuzzleCompleted;
        GameResultManager.OnGameResult -= HandleGameResult;

        if (chaseRestart != null)
        {
            chaseRestart.Respawned -= HandleChaseRespawned;
            chaseRestart.NemesisFreed -= HandleChaseNemesisFreed;
            chaseRestart.ControlRegained -= HandleChaseControlRegained;
        }

        if (fogCycle != null) fogCycle.RouteCompleted -= HandleRouteCompleted;

        CancelEndGate();
        CancelSequence();
        UnregisterWinPresenter();

        // No coroutines here: the object is going away. Whatever the cinematic held is given back now.
        CinematicState.End();
        CinematicState.SetHudHidden(false);
        ReleaseFogCentre();
        PopShotFog();
        ResumeModuleTicks();
        if (lockedPlayer != null) lockedPlayer.IsDisabled = false;
        if ((brainOverridden || blendRestore != null) && brain != null) brain.DefaultBlend = previousBlend;
    }

    private void Start()
    {
        if (config == null)
        {
            Debug.LogError($"[{nameof(EscapeSequenceDirector)}] No config assigned: the escape " +
                           "sequence will not run.", this);
            enabled = false;
            return;
        }

        if (playerRunner == null) playerRunner = GetComponent<PlayerCinematicRunner>();
        if (playerRunner == null) playerRunner = gameObject.AddComponent<PlayerCinematicRunner>();

        if (stage.safeDoor != null)
        {
            safeDoorCentre = RendererCentre(stage.safeDoor.gameObject);
            safeDoorHinge = stage.safeDoor.HingePosition;
            safeDoorReach = stage.safeDoor.SwingReach;
        }

        // Only the sockets of the trigger puzzle: the fuse box and any other socket in the level do
        // not mark where the hub is.
        if (sockets == null || sockets.Length == 0)
            sockets = FindSocketsOfTriggerPuzzle();

        FindHubExits();

        // The sequence already ran (saved game): it does not replay. See the class doc.
        if (PuzzleStateManager.Exists &&
            PuzzleStateManager.Instance.IsPuzzleCompleted(config.TriggerPuzzleId))
        {
            phase = Phase.Done;
        }
    }

    private SocketInteractable[] FindSocketsOfTriggerPuzzle()
    {
        List<SocketInteractable> found = new List<SocketInteractable>();

        foreach (SocketInteractable socket in FindObjectsByType<SocketInteractable>(FindObjectsInactive.Exclude))
        {
            if (socket.LinkedPuzzleId == config.TriggerPuzzleId) found.Add(socket);
        }

        return found.ToArray();
    }

    /// <summary>
    /// Every door around the hub other than the centre one: on the sockets' floor, within
    /// <see cref="HubExitRadius"/> of them, and not already in the corridor lock's list. They are
    /// sealed when the last core goes in (<see cref="SealHubExits"/>), so the centre door is the
    /// only way out. Found here rather than listed by hand because a list can go stale, and one
    /// forgotten exit was enough for the player to leave the hub another way and never meet the
    /// Nemesis.
    /// </summary>
    private void FindHubExits()
    {
        hubExits.Clear();
        if (sockets == null || sockets.Length == 0) return;

        Vector3 hub = Vector3.zero;
        int count = 0;
        foreach (SocketInteractable socket in sockets)
        {
            if (socket == null) continue;
            hub += socket.transform.position;
            count++;
        }
        if (count == 0) return;
        hub /= count;

        foreach (DoorInteractable door in FindObjectsByType<DoorInteractable>(FindObjectsInactive.Include))
        {
            if (door == stage.safeDoor) continue;
            if (corridorLock != null && corridorLock.Lists(door)) continue;

            Vector3 offset = door.transform.position - hub;
            if (Mathf.Abs(offset.y) > HubSameFloor) continue;
            offset.y = 0f;
            if (offset.magnitude > HubExitRadius) continue;

            hubExits.Add(door);
        }

        if (hubExits.Count > 0)
            Debug.Log($"[{nameof(EscapeSequenceDirector)}] The last core also seals the hub's other " +
                      $"exits: {string.Join(", ", hubExits.ConvertAll(d => d.name))}.", this);
    }

    /// <summary>Seals the hub's other exits, once per run, shutting any that is open (a normal
    /// close: the player is still playing, and the slam is kept for the corridor).</summary>
    private void SealHubExits(bool quiet)
    {
        if (hubExitsSealed || corridorLock == null) return;
        hubExitsSealed = true;

        foreach (DoorInteractable door in hubExits) corridorLock.LockDoor(door, config, quiet);
    }

    /// <summary>
    /// Arms the sequence from the top as if the third core had just gone in, without solving the
    /// puzzle. For <see cref="EscapeSequenceTestKey"/>: it also works mid-chase or after the escape
    /// ended without a result screen (a result screen blocks the key; use its own buttons),
    /// tearing down whatever the previous one left (the escape's systems, the locked doors, the
    /// gate). The player is put inside the hub, in front of the centre door, wherever they were —
    /// the sequence assumes it starts there. Ignored while a cinematic is playing.
    ///
    /// Pressed while a capture is being resolved (the grab, the black screen, the stand-up), it
    /// waits for the capture to finish: taking the Nemesis in the middle of it froze its Catch state,
    /// and the screen never came back from black.
    /// </summary>
    public void StartForTest()
    {
        if (config == null || IsPlaying) return;

        if (CaptureInProgress())
        {
            testStartPending = true;
            return;
        }
        testStartPending = false;

        ResetForReplay();
        PlacePlayerForTest();
        ArmEscape(quiet: true);
    }

    /// <summary>
    /// The F4 key (<see cref="EscapeSequenceTestKey"/>, editor and Development builds only): wins the module
    /// the escape closes (M1) the way a run does when the last core goes in. Its timer starts if it
    /// never had, the player is put inside the hub, and the trigger puzzle is completed: the module
    /// resolves and the escape arms by its usual path. The cores do not show in the sockets. Once
    /// the puzzle is completed, or during a capture, it does nothing.
    /// </summary>
    public void WinModuleForTest()
    {
        if (config == null || phase != Phase.Idle || CaptureInProgress()) return;
        if (!PuzzleStateManager.Exists || PuzzleStateManager.Instance.IsPuzzleCompleted(config.TriggerPuzzleId)) return;

        ActivateModuleClosedByTrigger();
        PlacePlayerForTest();
        PuzzleStateManager.Instance.SetPuzzleCompleted(config.TriggerPuzzleId);
    }

    /// <summary>ResolveModule ignores a module that never started: start it first.</summary>
    private void ActivateModuleClosedByTrigger()
    {
        if (!ModuleManager.Exists) return;

        IReadOnlyList<ModuleRuntime> modules = ModuleManager.Instance.GetAllModules();
        for (int i = 0; i < modules.Count; i++)
        {
            if (modules[i].Data == null || modules[i].Data.AssociatedPuzzleId != config.TriggerPuzzleId) continue;
            if (!modules[i].HasBeenActivated) ModuleManager.Instance.ActivateModule(i);
            return;
        }
    }

    /// <summary>A capture is under way: the player grabbed, on the black screen or getting up, or the
    /// Nemesis in its own Catch state (a pull-out from a hiding spot starts before the grab).</summary>
    private bool CaptureInProgress()
    {
        PlayerStateManager player = PlayerRegistry.Current;
        if (player != null && player.IsRecoveringFromCapture) return true;
        return actor != null && actor.IsNemesisCatching;
    }

    private void ResetForReplay()
    {
        CinematicState.SetHudHidden(false);
        CancelSequence();
        CancelEndGate();
        EndEscapeSystems();
        UnregisterWinPresenter();
        revealArmed = false;
        hubExitsSealed = false;

        // UnlockAll gives the safe door and the hub's exits back too: they were sealed through the
        // same lock.
        if (corridorLock != null) corridorLock.UnlockAll();
        if (stage.endGate != null) stage.endGate.CloseImmediate();
        if (gateSlam != null) gateSlam.ResetDust();
        ReleaseShots();
        PopShotFog();

        if (playerRunner != null) playerRunner.Stop();
        ResumeModuleTicks();
    }

    /// <summary>Inside the hub, <see cref="TestStartDistance"/> from the centre door and facing it:
    /// where a real run is when the last core goes in.</summary>
    private void PlacePlayerForTest()
    {
        PlayerStateManager player = PlayerRegistry.Current;
        if (player == null || stage.safeDoor == null || stage.playerSpot == null) return;

        Vector3 door = safeDoorCentre;
        Vector3 toCorridor = CorridorSideOf(door);
        if (toCorridor.sqrMagnitude < 0.0001f) return;

        Vector3 position = door - toCorridor * TestStartDistance;
        position.y = stage.playerSpot.position.y;

        player.TeleportTo(position, Quaternion.LookRotation(toCorridor));

        PlayerCameraController look = FindAnyObjectByType<PlayerCameraController>();
        if (look != null) look.FaceYaw(Quaternion.LookRotation(toCorridor).eulerAngles.y);
    }

    /// <summary>From a point by the corridor's side wall (the centre door), the flat direction
    /// straight across into the corridor: towards its centre line, which Player_Spot stands on.</summary>
    private Vector3 CorridorSideOf(Vector3 point)
    {
        if (stage.playerSpot == null) return Vector3.zero;

        Vector3 axis = stage.endGate != null
            ? stage.endGate.transform.position - stage.playerSpot.position
            : stage.playerSpot.forward;
        axis.y = 0f;
        if (axis.sqrMagnitude < 0.0001f) return Vector3.zero;
        axis.Normalize();

        Vector3 across = stage.playerSpot.position - point;
        across.y = 0f;
        across -= Vector3.Project(across, axis);
        return across.sqrMagnitude > 0.0001f ? across.normalized : Vector3.zero;
    }

    private static Vector3 RendererCentre(GameObject go)
    {
        Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return go.transform.position;

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        return bounds.center;
    }

    private void Update()
    {
        // A test start held back by a capture, now that it is over.
        if (testStartPending && !IsPlaying && !CaptureInProgress()) StartForTest();

        if (phase == Phase.Armed)
        {
            if (ReadyForReveal()) StartReveal();
            return;
        }

        if (IsPlaying && SkipPressed()) skipRequested = true;
    }

    // Legacy input, like the wake-up cinematic: the project runs both input backends.
    private bool SkipPressed()
    {
        if (!config.Skippable) return false;
        if (PauseManager.IsGameplayInputBlocked) return false;
        if (LoadingScreen.IsLoading) return false;

        return Input.GetKeyDown(config.SkipKey);
    }

    // ── Trigger ─────────────────────────────────────────────────────────────

    private void HandlePuzzleCompleted(string puzzleId)
    {
        if (phase != Phase.Idle || config == null || puzzleId != config.TriggerPuzzleId) return;

        ArmEscape(quiet: false);
    }

    /// <summary>
    /// The last core is in. Nothing cuts and nothing on the sockets changes, but the room answers:
    /// every door of the hub shuts and locks, the centre one included, and a moment later that one
    /// alone opens again. The player keeps playing, and the only way on is the corridor behind it,
    /// where the cinematic waits (<see cref="ReadyForReveal"/>).
    /// </summary>
    private void ArmEscape(bool quiet)
    {
        phase = Phase.Armed;
        revealArmed = false;

        SealHubExits(quiet);

        // The centre door goes with them, and comes back on its own (OpenSafeDoorAfterAsync).
        if (stage.safeDoor != null && corridorLock != null)
            corridorLock.LockDoor(stage.safeDoor, config, quiet);

        // Asleep until the slam in a normal run. Awake (the test key, after a chase), it must not
        // hunt the player on the way out of the hub: it waits where the slam would put it, eyes shut.
        if (actor != null && actor.IsNemesisAwake && actor.TryTakeControl())
        {
            actor.WarpTo(stage.nemesisCorridorEnd);
            actor.SetEyesVisible(false);
        }

        if (stage.revealTrigger == null)
            Debug.LogWarning($"[{nameof(EscapeSequenceDirector)}] No reveal trigger on the Stage: the " +
                             "cinematic starts as soon as the player is out of the safe room. Add an " +
                             "EscapeRevealTrigger just past the centre door.", this);

        OpenSafeDoorAfterAsync(config.SafeDoorOpensAfter, NewSequenceToken()).Forget();
    }

    /// <summary>
    /// The lock-down holds for a moment and then the centre door opens by itself: the way out,
    /// named. It waits out the door's own closing swing first — a door mid-swing refuses to open —
    /// and unseals it, since the lock-down had just sealed it with the rest.
    /// </summary>
    private async UniTaskVoid OpenSafeDoorAfterAsync(float seconds, CancellationToken token)
    {
        if (seconds > 0f) await UniTask.Delay(TimeSpan.FromSeconds(seconds), cancellationToken: token);

        DoorInteractable door = stage.safeDoor;
        if (phase != Phase.Armed || door == null) return;

        float guard = 0f;
        while (door.IsAnimating && guard < 3f)
        {
            await UniTask.Yield(PlayerLoopTiming.Update, token);
            guard += Time.deltaTime;
        }

        if (phase != Phase.Armed) return;

        door.SetSequenceLocked(false);
        if (!door.IsOpen) door.OpenDoor();
    }

    // ── The slam and the reveal ─────────────────────────────────────────────

    /// <summary>
    /// Whether the cinematic can start this frame. The player has been in the reveal trigger (that
    /// arms it, once), and now: is out in the corridor, and is clear of the centre door's swing —
    /// the door slams behind them as it starts, and must not sweep its leaf through them. Armed and
    /// not ready, the player walks on with control until they are; wherever that is.
    /// </summary>
    private bool ReadyForReveal()
    {
        // Not under a menu: the cinematic would play frozen behind it.
        if (PauseManager.IsGameplayInputBlocked) return false;

        Transform player = PlayerRegistry.CurrentTransform;
        if (player == null) return false;

        if (!revealArmed)
            revealArmed = stage.revealTrigger != null
                ? stage.revealTrigger.Contains(player.position)
                : IsOutOfSafeRoom(player.position);

        // Out in the corridor NOW, not only when it was armed: a player who stepped out and back into
        // the hub would otherwise be sealed in the safe zone by the slam meant to shut them out.
        return revealArmed && OnCorridorSide(player.position) && ClearOfSafeDoorSwing(player.position);
    }

    /// <summary>Past the centre door's wall line, on the corridor side, by
    /// <see cref="CorridorSideMargin"/>. Measured from the hinge, which stands in that line whether
    /// the door is open or shut.</summary>
    private bool OnCorridorSide(Vector3 point)
    {
        if (stage.safeDoor == null) return true;

        Vector3 toCorridor = CorridorSideOf(safeDoorCentre);
        if (toCorridor.sqrMagnitude < 0.0001f) return true;

        Vector3 offset = point - safeDoorHinge;
        offset.y = 0f;
        return Vector3.Dot(offset, toCorridor) > CorridorSideMargin;
    }

    /// <summary>On the corridor side of the centre door, a step past it. Only the net for a Stage
    /// with no reveal trigger.</summary>
    private bool IsOutOfSafeRoom(Vector3 point)
    {
        Vector3 toCorridor = CorridorSideOf(safeDoorCentre);
        if (toCorridor.sqrMagnitude < 0.0001f) return true;

        Vector3 offset = point - safeDoorCentre;
        offset.y = 0f;
        return Vector3.Dot(offset, toCorridor) > 1f;
    }

    /// <summary>The centre door can shut without its leaf going through a player standing here.</summary>
    private bool ClearOfSafeDoorSwing(Vector3 point)
    {
        DoorInteractable door = stage.safeDoor;
        if (door == null || (!door.IsOpen && !door.IsAnimating)) return true;

        Vector3 gap = point - safeDoorHinge;
        gap.y = 0f;
        return gap.magnitude > safeDoorReach + SwingClearance;
    }

    private void StartReveal()
    {
        phase = Phase.Reveal;
        skipRequested = false;
        RunRevealAsync(NewSequenceToken()).Forget();
    }

    /// <summary>
    /// From the slam to the handover. Cut to the wide shot of the corridor: every open door slams
    /// shut at once, the centre door behind the player among them, and everything locks; the dense
    /// fog rolls in, and the Nemesis stands at the far end, a shape in the dark with its eyes shut.
    /// A hold of silence. The shot pans round to the far end; cut to the eyes opening; cut to the
    /// wide shot over the player's shoulder as it charges; once it has covered the config's
    /// distance, cut to the player's own view, turned its way on the frame of the cut (the turn is
    /// never seen): control comes back and the chase is on. At the time cap whatever happens.
    /// </summary>
    /// <param name="retry">The player was caught in the chase and pressed Retry: the doors are still
    /// slammed and locked, so there is no security-camera shot, no slam and no hold — it plays from
    /// the turn to look (or from the eyes, <see cref="SO_EscapeSequenceConfig.RetryFromEyes"/>).</param>
    private async UniTaskVoid RunRevealAsync(CancellationToken token, bool retry = false)
    {
        try
        {
            await PlayRevealAsync(token, retry);
        }
        catch (OperationCanceledException)
        {
            // Cancelled by whatever ended or replaced it (a result, a retry, the test key, the
            // director going away): each of those already gives back what the cinematic held.
            return;
        }
        catch (Exception e)
        {
            // A throw mid-shot left the player frozen, the skip prompt up and a shot on the air.
            // All of it is given back and the chase starts from here, so the run never hangs in a
            // reveal nothing ends. A result that already ended it has cleaned up on its own.
            Debug.LogException(e, this);
            if (phase != Phase.Reveal) return;

            CinematicState.SetHudHidden(false);
            ResumeModuleTicks();
        }

        ReleaseShots();
        FinishReveal();
    }

    /// <summary>The shots of <see cref="RunRevealAsync"/>, up to the handover (which it does).</summary>
    private async UniTask PlayRevealAsync(CancellationToken token, bool retry)
    {
        PlayerStateManager player = PlayerRegistry.Current;
        bool fromEyes = retry && config.RetryFromEyes;

        BeginCinematic();
        if (retry)
        {
            ReleaseShots();
        }
        else
        {
            CutTo(slamShot);

            // The security camera's view: the facility watching, no gameplay HUD over it.
            CinematicState.SetHudHidden(slamShot != null);
        }

        // Facing the way they came out of the door, camera included, whatever the mouse was doing
        // as they crossed it. The cut hides it, and it is what makes the turn that follows always
        // the same quarter turn to the far end instead of however far round they happened to be.
        if (player != null) FacePlayerOutOfDoor(player);

        // A short step at most (the trigger is just past the door), hidden by the cut: the wide
        // shot frames the player the same every time. The facing just set is kept.
        if (player != null && (config.SnapPlayerToMark || retry) && stage.playerCorridorMark != null)
        {
            Vector3 mark = stage.playerCorridorMark.position;
            mark.y = player.transform.position.y;

            Vector3 facing = player.PlayerBody != null ? Flat(player.PlayerBody.forward) : Vector3.zero;
            player.TeleportTo(mark, facing.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(facing)
                : player.transform.rotation);
        }

        if (retry) SealEveryDoor();
        else SlamEveryDoor();

        // The dense fog comes in, clock stopped: the shots are in it. A fog of the cinematic's own,
        // if the config gives it one, goes on top until the cut back — and the security camera's
        // own on top of that while it is on the air (LeaveSlamShot swaps it back).
        BeginFogCycle();
        PushShotFog(!retry && config.SlamShotFog != null ? config.SlamShotFog : config.RevealShotFog);

        bool hasNemesis = actor != null && stage.nemesisCorridorEnd != null && actor.TryTakeControl();
        if (hasNemesis)
        {
            actor.WarpTo(stage.nemesisCorridorEnd);
            actor.SetEyesVisible(false);
        }

        Vector3 farEnd = hasNemesis ? actor.Body.position
                       : stage.nemesisCorridorEnd != null ? stage.nemesisCorridorEnd.position
                       : transform.position;

        // The hold: nothing but the fog closing in.
        if (!retry) await WaitOrSkip(config.TensionSeconds, token);

        // The turn round to the far end of the corridor. From the player's own view by default:
        // they turn where they stand, see the corridor the way they will see it with control back,
        // and nothing has to be re-aimed at the handover.
        Vector3 farEndEyes = farEnd + Vector3.up * NemesisEyeHeight;

        // A retry from the eyes never sees the turn: they already look down the corridor.
        if (fromEyes && player != null) AimPlayerViewAt(player, farEndEyes);

        if (!skipRequested && !fromEyes)
        {
            if (config.PanOnPlayerView && player != null)
            {
                // The cut back to the player's camera: the shot steps down and the turn starts there,
                // with the HUD back since it is their own view again.
                ReleaseShots();
                LeaveSlamShot();
                await TurnPlayerViewTo(player, farEndEyes, config.PanSeconds, token);
            }
            else if (slamShot != null && slamShot.IsLive)
            {
                slamShot.BeginPan(farEndEyes, config.PanSeconds, config.PanCurve, config.PanTurnSign);

                while (slamShot.IsPanning && !skipRequested)
                    await UniTask.Yield(PlayerLoopTiming.Update, token);
            }
        }

        // Past the security camera, whichever way it went (a skip included).
        LeaveSlamShot();

        // The eyes open. Whatever was skipped, they are open from here on.
        if (hasNemesis) actor.SetEyesVisible(true);
        if (!skipRequested && eyesShot != null)
        {
            // Trained on the eyes themselves: the shot is a 10° telephoto, and a framing authored
            // for one model's height lands on the mouth of a taller one.
            CutTo(eyesShot);
            if (hasNemesis) eyesShot.LockOn(actor.EyesPoint);
            await HoldEyesShotAsync(hasNemesis, token);
        }

        // The charge: it runs at the player, and control comes back once it has covered the
        // distance — mid-stride, the chase goes on from there.
        //
        // Driven by the Nemesis's own chase from the first stride, not puppeteered (14/11/2026, asked
        // by Iñaki): its machine paths it, avoids what is in the way and gets itself unstuck the way
        // it does in the chase. A puppeteered run that met an obstacle stood pressed against it until
        // the time cap. Only the speed is the cinematic's (the config's charge speed); the chase's
        // own pace takes over at the handover (BeginChase starts the pursuit again).
        Vector3 chargeFrom = hasNemesis ? actor.Body.position : farEnd;
        if (!skipRequested && hasNemesis && player != null)
        {
            // Back to the player's view for the charge, so control comes back with no cut at all.
            if (config.ChargeOnPlayerView) ReleaseShots();
            else CutTo(chargeShot);

            StartChargeChase();
            PlaySound(config.RevealSoundId, actor.Body.position);

            float elapsed = 0f;
            while (!skipRequested && elapsed < config.ChargeMaxSeconds &&
                   HorizontalGap(actor.Body.position, chargeFrom) < config.ChargeDistance)
            {
                await UniTask.Yield(PlayerLoopTiming.Update, token);
                elapsed += Time.deltaTime;
            }
        }

        // However it ended, it ends where the charge would have got it: cut short, it is put there
        // now (taken back for the warp: the handover gives it to its chase again). Never nearer
        // than that.
        if (hasNemesis && player != null &&
            HorizontalGap(actor.Body.position, chargeFrom) < config.ChargeDistance &&
            actor.TryTakeControl())
        {
            Vector3 toPlayer = Flat(player.transform.position - chargeFrom);
            float run = Mathf.Min(config.ChargeDistance, Mathf.Max(0f, toPlayer.magnitude - 1f));
            if (toPlayer.sqrMagnitude > 0.0001f)
                actor.WarpTo(chargeFrom + toPlayer.normalized * run, Quaternion.LookRotation(toPlayer).eulerAngles.y);
        }

        // Only when the player was not the one who turned: on the frame of the cut, so the turn is
        // never seen. After a turn of their own they are already looking at it, and re-aiming here
        // would jerk the view they just settled into.
        if (player != null && (skipRequested || !config.PanOnPlayerView))
            AimPlayerViewAt(player, hasNemesis ? actor.Body.position : farEnd);
    }

    /// <summary>
    /// The charge's start: the Nemesis goes back to its own machine, and the escape pursuit is on
    /// (the ladder can only chase, and it always knows where the player is), at the charge's speed.
    /// The player is still the cinematic's; the rest of the chase (sirens, audio, the gate, the
    /// capture outcome) starts at the handover, as before. Without a pursuit on the rig there is
    /// nothing to make it chase, so it falls back to the puppeteered run.
    /// </summary>
    private void StartChargeChase()
    {
        PlayerStateManager player = PlayerRegistry.Current;

        if (pursuit == null)
        {
            actor.RunTo(player != null ? player.transform : null, config.ChargeSpeed);
            return;
        }

        actor.Release();
        pursuit.Begin(config);
        pursuit.OverrideSpeed(config.ChargeSpeed);
    }

    /// <summary>
    /// Every open door around the player slams shut on this frame, and every one of them locks:
    /// the corridor's, the hub's other exits (already sealed when the last core went in) and the
    /// centre door behind the player — there is no going back to the safe zone.
    /// </summary>
    private void SlamEveryDoor()
    {
        if (corridorLock != null)
        {
            corridorLock.SlamAllNow(config);
            foreach (DoorInteractable door in hubExits) corridorLock.SlamDoor(door, config);
            if (stage.safeDoor != null) corridorLock.SlamDoor(stage.safeDoor, config);
        }
        else if (stage.safeDoor != null)
        {
            stage.safeDoor.SetSequenceLocked(true);
            stage.safeDoor.Slam(config.DoorSlamSeconds, config.DoorSlamSoundId);
        }

        hubExitsSealed = true;
    }

    /// <summary>Every seal back on, quietly: a replay of the reveal starts with the doors already
    /// shut and locked (nothing may have opened one, and a way back to the safe zone would end it).</summary>
    private void SealEveryDoor()
    {
        if (corridorLock != null)
        {
            corridorLock.LockAllNow();
            if (stage.safeDoor != null) corridorLock.LockDoor(stage.safeDoor, config, quiet: true);
            foreach (DoorInteractable door in hubExits) corridorLock.LockDoor(door, config, quiet: true);
        }
        else if (stage.safeDoor != null)
        {
            stage.safeDoor.SetSequenceLocked(true);
        }

        hubExitsSealed = true;
    }

    /// <summary>
    /// Points the player, body and camera, straight out of the centre door into the corridor: the
    /// way they were walking when they crossed it, whatever the mouse had been doing. Done on the
    /// frame of the cut, so it is never seen — and it is what the turn to the far end starts from.
    /// </summary>
    private void FacePlayerOutOfDoor(PlayerStateManager player)
    {
        Vector3 toCorridor = CorridorSideOf(safeDoorCentre);
        if (toCorridor.sqrMagnitude < 0.0001f) return;

        if (player.PlayerBody != null) player.PlayerBody.forward = toCorridor;
        player.NextDirection = toCorridor;

        PlayerCameraController look = FindAnyObjectByType<PlayerCameraController>();
        if (look != null) look.FaceYaw(Quaternion.LookRotation(toCorridor).eulerAngles.y);
    }

    /// <summary>
    /// The turn to the far end of the corridor, done by the player where they stand and seen
    /// from their own camera: the body turns with the view, so what they are looking at when it
    /// ends is what they get when control comes back — nothing is re-aimed behind a cut, and there
    /// is nothing to be disoriented by.
    ///
    /// Which way round is the config's turn sign: half a turn has no short way to speak of, and one
    /// side sweeps the corridor while the other sweeps a wall.
    /// </summary>
    private async UniTask TurnPlayerViewTo(PlayerStateManager player, Vector3 point, float seconds,
                                           CancellationToken token)
    {
        PlayerCameraController look = FindAnyObjectByType<PlayerCameraController>();
        if (player == null || look == null) return;

        Vector3 to = Flat(point - player.transform.position);
        if (to.sqrMagnitude < 0.0001f) return;
        to.Normalize();

        CinemachineOrbitalFollow orbital = look.GetComponent<CinemachineOrbitalFollow>();
        float fromYaw = orbital != null ? orbital.HorizontalAxis.Value : player.transform.eulerAngles.y;
        float fromVertical = orbital != null ? orbital.VerticalAxis.Value : 0f;
        float fromBodyYaw = player.PlayerBody != null ? player.PlayerBody.eulerAngles.y : fromYaw;

        // Same shoulder rule as the cut version: the camera sits off the line so the player's own
        // head does not cover what they are looking at.
        float side = look.Config != null && look.Config.ShoulderOffset.x < 0f ? -1f : 1f;
        float bodyYaw = Quaternion.LookRotation(to).eulerAngles.y;
        float toYaw = bodyYaw - side * config.RevealCameraSideAngle;

        // The short way round, always: the player turns their head the way a person would. Coming
        // out of the centre door they are facing into the corridor, so the far end is a quarter
        // turn to the left — anything longer reads as being spun around. (The config's turn sign
        // is for the camera pan, which starts from a framing that has no natural short way.)
        float delta = Mathf.DeltaAngle(fromYaw, toYaw);

        AnimationCurve curve = config.PanCurve;
        float elapsed = 0f;
        while (elapsed < seconds && !skipRequested)
        {
            await UniTask.Yield(PlayerLoopTiming.Update, token);
            elapsed += Time.deltaTime;

            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, seconds));
            float k = curve != null && curve.length > 0 ? curve.Evaluate(t) : Mathf.SmoothStep(0f, 1f, t);

            look.FaceYaw(fromYaw + delta * k);
            if (orbital != null)
                orbital.VerticalAxis.Value =
                    orbital.VerticalAxis.ClampValue(Mathf.Lerp(fromVertical, config.RevealCameraVertical, k));

            // The body turns with the view: it is the player turning round, not just the camera.
            Vector3 facing = Quaternion.Euler(0f, Mathf.LerpAngle(fromBodyYaw, bodyYaw, k), 0f) * Vector3.forward;
            if (player.PlayerBody != null) player.PlayerBody.forward = facing;
            player.NextDirection = facing;
        }
    }

    /// <summary>
    /// Turns the player to a point, their camera behind them looking at it, at once: done on the
    /// frame of a cut, so the turn is never seen. The camera sits the config's side angle off the
    /// line, towards the side the rig's shoulder offset leaves open — straight behind, the player's
    /// own head covered the eyes. And at the config's height: the rig's default ring looks at the
    /// floor.
    /// </summary>
    private void AimPlayerViewAt(PlayerStateManager player, Vector3 point)
    {
        Vector3 to = point - player.transform.position;
        to.y = 0f;
        if (to.sqrMagnitude < 0.0001f) return;
        to.Normalize();

        // The body and the way it moves off, not the root: the camera's pivot hangs from the root.
        if (player.PlayerBody != null) player.PlayerBody.forward = to;
        player.NextDirection = to;

        PlayerCameraController look = FindAnyObjectByType<PlayerCameraController>();
        if (look == null) return;

        // Shoulder to the right (the rig's default): the player stands left of centre, so the camera
        // turns left of the line and what it looks at lands right of them.
        float side = look.Config != null && look.Config.ShoulderOffset.x < 0f ? -1f : 1f;
        look.FaceYaw(Quaternion.LookRotation(to).eulerAngles.y - side * config.RevealCameraSideAngle);

        CinemachineOrbitalFollow orbital = look.GetComponent<CinemachineOrbitalFollow>();
        if (orbital != null) orbital.VerticalAxis.Value = orbital.VerticalAxis.ClampValue(config.RevealCameraVertical);

        // A cut, not a swing: the rig forgets where it was, damping and all.
        CinemachineCamera cam = look.GetComponent<CinemachineCamera>();
        if (cam != null) cam.PreviousStateIsValid = false;
    }

    /// <summary>
    /// The handoff: control, the Nemesis's chase, the sirens and the fog's breathing, on the same
    /// frame. The player looks down the corridor at the Nemesis coming; the way out is behind them.
    /// </summary>
    private void FinishReveal()
    {
        EndCinematic();
        BeginChase();
    }

    private void BeginChase()
    {
        phase = Phase.Escape;

        // Mid-stride if it is still running: the chase state sets its own gait on the same frame.
        if (actor != null)
        {
            actor.SetEyesVisible(true);
            actor.Release();
        }
        if (pursuit != null) pursuit.Begin(config);
        if (chaseRestart != null) chaseRestart.Begin(stage.chaseCheckpoint, config.CaptureOutcome);

        // Normally under way since the slam; this is the net if it never got there.
        BeginFogCycle();

        // The breathing starts closed, with the clock running: the first thing the player sees is
        // the eyes coming, and only then does the fog open on the rest of it.
        if (fogCycle != null) fogCycle.Restart();

        // The alarm goes off with the chase: sirens and sound on the frame control comes back.
        if (alarmLights != null) alarmLights.Begin(config);
        if (escapeAudio != null) escapeAudio.Begin(config);

        RegisterWinPresenter();
        ScheduleEndGate(PlayerPosition());
    }

    /// <summary>
    /// Brings the escape's fog in, once. The guard is not optional: a second Begin on a running
    /// cycle rebuilds its runtime presets and starts its clock over.
    /// </summary>
    private void BeginFogCycle()
    {
        if (fogCycle == null || fogCycle.IsRunning) return;

        fogCycle.RouteCompleted -= HandleRouteCompleted;
        fogCycle.RouteCompleted += HandleRouteCompleted;
        fogCycle.Begin(config);
    }

    // ── Capture, with Restart Chase: the chase starts over ──────────────────

    /// <summary>
    /// The player is back at Player_Spot, the screen still black: the chase is reset to how it
    /// started — the fog closed, the path from its first door, the gate shut again. The gate opens
    /// on its own schedule once the player is up. (Only raised with Restart Chase: a game over
    /// ends the run instead, see <see cref="EscapeChaseRestart"/>.)
    /// </summary>
    private void HandleChaseRespawned()
    {
        if (phase != Phase.Escape) return;

        CancelSequence();

        // Closed and still while the screen is black and the player gets up: the breathing starts
        // over when they have control (HandleChaseControlRegained), not behind the black screen.
        if (fogCycle != null)
        {
            fogCycle.Restart();
            fogCycle.Hold(open: false);
        }

        CancelEndGate();
        if (stage.endGate != null) stage.endGate.CloseImmediate();

        // Every seal again, quietly: nothing should have opened one, but a way back into the safe
        // zone would end the chase for good. Player_Spot is well clear of every leaf.
        if (corridorLock != null)
        {
            corridorLock.LockAllNow();
            if (stage.safeDoor != null) corridorLock.LockDoor(stage.safeDoor, config, quiet: true);
            foreach (DoorInteractable door in hubExits) corridorLock.LockDoor(door, config, quiet: true);
        }
    }

    /// <summary>The Nemesis has let go: it waits on the chase's start mark, behind the player, until
    /// they are up.</summary>
    private void HandleChaseNemesisFreed()
    {
        if (phase != Phase.Escape || actor == null) return;

        if (actor.TryTakeControl()) actor.WarpTo(stage.nemesisApproachStart);
    }

    private void HandleChaseControlRegained()
    {
        if (phase != Phase.Escape) return;

        // The fog breathes again from closed, the path from its first door.
        if (fogCycle != null) fogCycle.Restart();

        ScheduleEndGate(PlayerPosition());
        ReleaseNemesisAfterAsync(config.RestartNemesisDelay, NewSequenceToken()).Forget();
    }

    private async UniTaskVoid ReleaseNemesisAfterAsync(float seconds, CancellationToken token)
    {
        if (seconds > 0f) await UniTask.Delay(TimeSpan.FromSeconds(seconds), cancellationToken: token);
        if (phase == Phase.Escape && actor != null) actor.Release();
    }

    // ── Gate ────────────────────────────────────────────────────────────────

    /// <summary>
    /// The gate opens during the chase, not before it, and finishes as a player who sprinted for it
    /// gets there. Its opening has a fixed length (the sound is cut to it), so what is timed here is
    /// the START: the run from <paramref name="from"/> takes R seconds, the opening takes D, so it
    /// starts R - D from now — at once when D is the longer one.
    /// </summary>
    private void ScheduleEndGate(Vector3 from)
    {
        if (stage.endGate == null) return;

        CancelEndGate();
        endGateCts = CancellationTokenSource.CreateLinkedTokenSource(this.GetCancellationTokenOnDestroy());

        float startIn = Mathf.Max(0f, RunToEndGateSeconds(from) - stage.endGate.OpenDuration);
        OpenEndGateAfterAsync(startIn, endGateCts.Token).Forget();
    }

    // Scaled time, like the chase it is counted against. A cancel (a restart, the ending, the
    // director going away) throws out of the delay and the gate is left alone.
    private async UniTaskVoid OpenEndGateAfterAsync(float seconds, CancellationToken token)
    {
        if (seconds > 0f) await UniTask.Delay(TimeSpan.FromSeconds(seconds), cancellationToken: token);
        stage.endGate.Open();
    }

    private void CancelEndGate()
    {
        endGateCts?.Cancel();
        endGateCts?.Dispose();
        endGateCts = null;
    }

    /// <summary>The sprint to the gate in a straight line, with the player's sprint of this moment
    /// (so a module penalty moves the gate too), plus the slack.</summary>
    private float RunToEndGateSeconds(Vector3 from)
    {
        Vector3 to = stage.endGate.transform.position;
        from.y = to.y = 0f;

        return Vector3.Distance(from, to) / SprintSpeedOf(PlayerRegistry.Current) + config.EndGateSlackSeconds;
    }

    // Same product the moving state uses (and NemesisEscapePursuit): EffectiveMoveSpeed carries the
    // legs penalty and SprintPenaltyFactor the chest one.
    private static float SprintSpeedOf(PlayerStateManager player)
    {
        if (player == null || player.Movement == null) return 4.5f;
        return Mathf.Max(0.1f, player.EffectiveMoveSpeed * player.Movement.SprintSpeedMultiplier *
                               player.SprintPenaltyFactor);
    }

    /// <summary>
    /// The player got to the last door of the route. This only reports it: nothing ends and nothing
    /// is cut, so the Nemesis keeps chasing until the level's WinTrigger, past the gate, takes over.
    /// </summary>
    private void HandleRouteCompleted()
    {
        if (phase != Phase.Escape) return;

        GateReached?.Invoke();
        onGateReached.Invoke();
    }

    // ── Ending ──────────────────────────────────────────────────────────────

    /// <summary>
    /// The player crossed the WinTrigger. During the chase this plays the last shots before the win
    /// screen; outside it the win goes through at once.
    /// </summary>
    public void PresentWin(Action commit)
    {
        if (commit == null) return;
        if (phase != Phase.Escape)
        {
            commit();
            return;
        }

        phase = Phase.Ending;
        skipRequested = false;
        RunEndingAsync(commit, NewSequenceToken()).Forget();
    }

    /// <summary>
    /// The gate's security camera, a few seconds behind the player: the scene is rewound. The player
    /// is put back <see cref="SO_EscapeSequenceConfig.EndingRunUpDistance"/> before the gate and
    /// runs through it at their sprint, the Nemesis on their heels; the gate starts to fall as soon
    /// as they are clear of it and lands in the Nemesis's face, in a burst of dust, a beat before it
    /// arrives, and it is left stuck on the corridor side. Then the win. The shot stays up behind
    /// the win screen (which freezes the game).
    ///
    /// Timed, not scripted to a clock: the player's run decides when the gate falls, and the
    /// Nemesis's start is worked back from where it must be when the gate lands, so a slower player
    /// (a legs or chest penalty) leaves it further back instead of breaking the beat.
    /// </summary>
    private async UniTaskVoid RunEndingAsync(Action commit, CancellationToken token)
    {
        try
        {
            await PlayEndingAsync(token);
        }
        catch (OperationCanceledException)
        {
            // Cancelled by whatever ended it (the director going away): it gave everything back.
            return;
        }
        catch (Exception e)
        {
            // A throw mid-shot: what would have stayed up behind the win screen (the shot, its fog,
            // the frozen player) is given back instead, and the win still goes through below. The
            // module clock stays paused for the win, as on the normal path; the hand-over past the
            // ending resumes it. A result that already ended it has cleaned up on its own.
            Debug.LogException(e, this);
            if (phase != Phase.Ending) return;

            ReleaseShots();
            CinematicState.SetHudHidden(false);
            TearDownCinematic(releasePlayer: true);
        }

        // Standing wherever the run left them: the shot stays behind the win screen.
        if (playerRunner != null) playerRunner.Stop();

        // Only the skip prompt goes: the shot stays behind the win screen.
        CinematicState.End();

        // The run goes on past the gate (Zona 2): no win screen, so nothing of the ending stays up.
        Action continuation = endingConfig == null || endingConfig.ContinuesPastEnding ? ContinuePastEnding : null;
        if (continuation != null)
        {
            HandOverPastEnding();
            continuation();
            return;
        }

        commit();
    }

    /// <summary>The shots of <see cref="RunEndingAsync"/>, up to the win (which it commits).</summary>
    private async UniTask PlayEndingAsync(CancellationToken token)
    {
        PlayerStateManager player = PlayerRegistry.Current;

        BeginCinematic();

        // Won from here: no module may run out behind the shot.
        PauseModuleTicks();

        // The chase is over. Nothing hunts any more; the Nemesis is an actor again.
        if (pursuit != null) pursuit.End();
        if (chaseRestart != null) chaseRestart.End();
        CancelEndGate();

        // And it stops sounding like one: the alarm, the tension layer and the chase music come down
        // over a few seconds instead of playing on under the whole ending and cutting at the win.
        FadeOutChaseAudio();

        // Closed, and the gate shot's own fog on top: it ends just past the gate.
        if (fogCycle != null) fogCycle.Hold(open: false);
        PushShotFog(config.GateShotFog);

        bool hasNemesis = actor != null && stage.nemesisGateStop != null && actor.TryTakeControl();
        bool hasRun = player != null && stage.endGate != null && playerRunner != null;

        Vector3 gate = stage.endGate != null ? stage.endGate.transform.position : Vector3.zero;
        Vector3 axis = GateAxis(player);
        Vector3 runEnd = hasRun ? OnPlayerFloor(gate + axis * config.EndingRunPastGate, player) : Vector3.zero;
        float clearance = config.EndingSlamClearance;

        // The gate is open when the player crosses it; make sure, the run goes through it.
        if (stage.endGate != null) stage.endGate.Open();

        if (hasRun)
        {
            Vector3 runStart = OnPlayerFloor(gate - axis * config.EndingRunUpDistance, player);
            float sprint = SprintSpeedOf(player);

            player.TeleportTo(runStart, Quaternion.LookRotation(axis));
            PlacePursuerForEnding(hasNemesis, axis, runStart, sprint);

            // The fog around the runner: the player and the Nemesis are Unlit, so no light shows them
            // — the fog clearing round them is what does. It follows the player down the corridor
            // and, once the gate has landed, hands over to the Nemesis stuck against it.
            CentreFogOn(player.transform);
        }
        else if (hasNemesis)
        {
            // No one to run: the Nemesis alone, from where the run would have started it.
            actor.WarpTo(stage.nemesisGateStop.position - axis * config.EndingRunUpDistance,
                         Quaternion.LookRotation(axis).eulerAngles.y);
            actor.RunTo(stage.nemesisGateStop);
            CentreFogOn(actor.Body);
        }

        if (hasNemesis && stage.endGate != null) actor.FaceTowards(stage.endGate.transform);

        // A fixed security camera: no look target, the runners cross its frame.
        CutTo(gateShot);

        // The security camera again: no gameplay HUD over it, through to the win screen.
        CinematicState.SetHudHidden(gateShot != null);

        if (hasRun) playerRunner.RunTo(player, runEnd, SprintSpeedOf(player));

        // The player's run decides when it falls: as soon as they are clear of the gate. A wall that
        // stops the run (it never reaches its mark) ends the wait too, so the beat is never lost.
        while (hasRun && !skipRequested && playerRunner.IsRunning &&
               Vector3.Dot(Flat(player.transform.position - gate), axis) < clearance)
        {
            await UniTask.Yield(PlayerLoopTiming.Update, token);
        }

        if (skipRequested)
        {
            if (hasRun)
            {
                playerRunner.Stop();
                player.TeleportTo(runEnd, Quaternion.LookRotation(axis));
            }
            if (hasNemesis) actor.WarpTo(stage.nemesisGateStop);
            if (gateSlam != null) gateSlam.SlamNow(config.GateSlamSoundId);
            else if (stage.endGate != null) stage.endGate.CloseImmediate();
        }
        else if (gateSlam != null)
        {
            await gateSlam.SlamAsync(config.GateSlamSeconds, config.GateSlamSoundId, token);
        }
        else if (stage.endGate != null)
        {
            await stage.endGate.SlamShutAsync(config.GateSlamSeconds, token);
        }

        // The gate is down: the Nemesis stuck against it is what the shot is about now.
        if (hasNemesis) CentreFogOn(actor.Body);

        if (gateShot != null) gateShot.Shake(config.GateShakeAmplitude, config.GateShakeSeconds);

        // Stuck behind it, the Nemesis strikes at the gate it has just met.
        if (hasNemesis) await AttackGateAsync(token);

        // Through the dust: the Nemesis, left on the corridor side of the gate. Off by default: the
        // whole ending plays on the security camera.
        if (config.CutToDustShot && dustShot != null)
        {
            await WaitOrSkip(config.DustShotDelay, token);
            CutTo(dustShot, hasNemesis ? actor.Body : null);
        }

        await WaitOrSkip(config.EndingHoldSeconds, token);
    }

    /// <summary>
    /// The ending is over and <see cref="ContinuePastEnding"/> takes the run on: what stays up behind
    /// the win screen is given back instead — the shot, its fog and the fog's centre, the HUD, the
    /// player, the module clock, the sirens, the alarm and the escape's fog — and the win ReportWin
    /// flagged is taken back, so the next result (a module running out) can still end the run. Left
    /// as the ending put them: the doors locked, the gate down, and the Nemesis parked against it
    /// (still the actor's, its FSM off). Parked, it stops reporting how close it is, so that is
    /// zeroed here: the last value, on the player's heels, would hold the vignette up for good.
    /// </summary>
    private void HandOverPastEnding()
    {
        EndEscapeSystems();
        ReleaseShots();
        CinematicState.SetHudHidden(false);
        TearDownCinematic(releasePlayer: true);
        ResumeModuleTicks();
        UnregisterWinPresenter();
        phase = Phase.Done;

        NemesisEvents.ProximityChanged(0f);
        GameResultManager.ResetSession();
    }

    // The longest the ending waits for the Nemesis to reach its mark before it strikes where it
    // stands: a path that never gets there must not hold the ending.
    private const float NemesisArrivalMaxSeconds = 2f;

    /// <summary>
    /// The Nemesis strikes at the gate that has just fallen in its face. It lands a beat behind the
    /// gate (<see cref="SO_EscapeSequenceConfig.EndingNemesisArrivalDelay"/>), so this waits for it to
    /// stand on its mark first, holds there a moment facing the gate
    /// (<see cref="SO_EscapeSequenceConfig.EndingAttackDelay"/>), and only then throws the strike; when
    /// it lands (<see cref="SO_EscapeSequenceConfig.EndingStrikeImpactDelay"/>) it sounds and shakes
    /// the shot. It does not wait for the clip to end: the hold that follows covers it, and the win screen
    /// freezes the game on its last frame.
    /// </summary>
    private async UniTask AttackGateAsync(CancellationToken token)
    {
        float waited = 0f;
        while (!skipRequested && actor.IsMoving && waited < NemesisArrivalMaxSeconds)
        {
            await UniTask.Yield(PlayerLoopTiming.Update, token);
            waited += Time.deltaTime;
        }

        await WaitOrSkip(config.EndingAttackDelay, token);

        // A skip goes straight to the win, with the Nemesis already put on its mark.
        if (skipRequested || !actor.Attack()) return;

        // The blow lands: the same thud as its blows on Zona 2's gate, and the camera feels it.
        await WaitOrSkip(config.EndingStrikeImpactDelay, token);
        if (skipRequested) return;

        AudioClip clip = config.EndingStrikeClip;
        Transform at = stage.endGate != null ? stage.endGate.transform : actor.Body;
        if (clip != null && at != null && AudioManager.Exists)
            AudioManager.Instance.PlaySFX(clip, at.position, config.EndingStrikeVolume);
        if (gateShot != null && gateShot.IsLive) gateShot.Shake(config.GateShakeAmplitude, config.GateShakeSeconds);
    }

    private async UniTask WaitOrSkip(float seconds, CancellationToken token)
    {
        float elapsed = 0f;
        while (elapsed < seconds && !skipRequested)
        {
            await UniTask.Yield(PlayerLoopTiming.Update, token);
            elapsed += Time.deltaTime;
        }
    }

    /// <summary>
    /// The eyes shot's hold, with the eyes flaring in it: a hot core and a halo round it (the eyes'
    /// own bloom, see <see cref="NemesisEyes.SetFlare"/>) that come up just after the cut, are held,
    /// and ease back to what the eyes always are over the end of the hold — so the charge starts
    /// with them normal. Always leaves them at normal, a skip or a cancel included.
    /// </summary>
    private async UniTask HoldEyesShotAsync(bool hasNemesis, CancellationToken token)
    {
        float hold = config.EyesHoldSeconds;

        float power = config.EyesFlarePower;
        float coreRadius = config.EyesFlareCoreRadius;
        float haloIntensity = config.EyesFlareHaloIntensity;
        float haloRadius = config.EyesFlareHaloRadius;

        bool flares = power > 1.001f || coreRadius > 0.5f || haloIntensity > 0.001f;
        if (!hasNemesis || actor == null || !flares)
        {
            await WaitOrSkip(hold, token);
            return;
        }

        float rise = Mathf.Min(config.EyesFlareRiseSeconds, hold);
        float fall = Mathf.Min(config.EyesFlareFallSeconds, hold - rise);
        float fallStart = hold - fall;

        try
        {
            float elapsed = 0f;
            while (elapsed < hold && !skipRequested)
            {
                float up = rise > 0f ? Mathf.SmoothStep(0f, 1f, elapsed / rise) : 1f;
                float down = fall > 0f ? Mathf.SmoothStep(0f, 1f, (elapsed - fallStart) / fall) : 0f;
                actor.SetEyesFlare(up * (1f - down), power, coreRadius, haloIntensity, haloRadius);

                await UniTask.Yield(PlayerLoopTiming.Update, token);
                elapsed += Time.deltaTime;
            }
        }
        finally
        {
            if (actor != null) actor.SetEyesFlare(0f, power, coreRadius, haloIntensity, haloRadius);
        }
    }

    private void RegisterWinPresenter() => GameResultManager.WinPresenter = this;

    private void UnregisterWinPresenter()
    {
        if (ReferenceEquals(GameResultManager.WinPresenter, this)) GameResultManager.WinPresenter = null;
    }

    // ── End of the run ──────────────────────────────────────────────────────

    /// <summary>
    /// The run is over — the win after the last shot, or a defeat (the capture's game over, a
    /// module running out) at any point after the last core. What the escape still has running is
    /// stopped here: without this the sirens kept going, the fog kept cycling and the alarm kept
    /// sounding behind the result screen.
    /// </summary>
    private void HandleGameResult(GameResultModel result)
    {
        if (phase == Phase.Idle || phase == Phase.Done) return;

        // Caught in the chase: Retry replays the cinematic from the eyes instead of reloading the
        // level. Read before the teardown below ends the chase's systems.
        bool caughtInChase = phase == Phase.Escape && result.GameState == GameState.Lose &&
                             chaseRestart != null && chaseRestart.DefeatWasCapture;

        if (phase == Phase.Ending)
        {
            // The last shot stays up, frozen with the game: only what would still be heard goes.
            StopChaseSystems();
        }
        else
        {
            // A defeat in the middle of the cinematic drops its shots; the player stays as the
            // defeat left them.
            CancelSequence();
            ReleaseShots();
            if (phase == Phase.Reveal) TearDownCinematic(releasePlayer: false);
            CinematicState.SetHudHidden(false);
            EndEscapeSystems();
        }

        UnregisterWinPresenter();
        phase = Phase.Done;

        if (caughtInChase) GameResultManager.RetryInPlace = RetryFromEyes;
    }

    /// <summary>
    /// Retry after the Nemesis caught the player in the chase: the level stays as it is (the cores
    /// in, the doors locked) and only the last part of the cinematic plays again — the player at
    /// the corridor mark, the Nemesis back at the far end, eyes shut, then the eyes and the charge.
    /// </summary>
    /// <returns>false when there is nothing to replay it with (the usual Retry runs instead).</returns>
    private bool RetryFromEyes()
    {
        PlayerStateManager player = PlayerRegistry.Current;
        if (config == null || player == null || actor == null || stage.nemesisCorridorEnd == null)
            return false;

        CancelSequence();
        CancelEndGate();
        if (stage.endGate != null) stage.endGate.CloseImmediate();
        if (gateSlam != null) gateSlam.ResetDust();
        ReleaseShots();
        PopShotFog();
        CinematicState.SetHudHidden(false);

        // A capture that ended the run left both frozen: the player disabled, the Nemesis parked in
        // its Catch state waiting for a respawn.
        player.RecoverFromDefeat();
        actor.AbortCapture();

        phase = Phase.Reveal;
        skipRequested = false;
        RunRevealAsync(NewSequenceToken(), retry: true).Forget();
        return true;
    }

    private void EndEscapeSystems()
    {
        if (fogCycle != null) fogCycle.End();
        if (alarmLights != null) alarmLights.End();
        StopChaseSystems();
    }

    private void StopChaseSystems()
    {
        if (pursuit != null) pursuit.End();
        if (chaseRestart != null) chaseRestart.End();

        // The ending's fade-out finishes by itself: cutting it here (the win, or the hand-over past
        // the gate) would turn it back into the abrupt stop it replaces.
        if (escapeAudio != null && !escapeAudio.IsFadingOut) escapeAudio.Stop();
    }

    /// <summary>
    /// The chase is over: everything that sounded like it fades out over the config's seconds. The
    /// escape's own loops, and the chase music (found in the scene: it belongs to the Nemesis's
    /// audio, not to this sequence, and a puppeteered Nemesis never raises the state change that
    /// ends it by itself).
    /// </summary>
    private void FadeOutChaseAudio()
    {
        float seconds = config.ChaseAudioFadeOutSeconds;

        if (escapeAudio != null) escapeAudio.FadeOut(seconds);

        NemesisChaseMusic chaseMusic = FindAnyObjectByType<NemesisChaseMusic>();
        if (chaseMusic != null) chaseMusic.FadeOutForCinematic(seconds);
    }

    // ── Retired opening ─────────────────────────────────────────────────────

    /// <summary>
    /// Called by <see cref="EscapeBeatReceiver"/> for the markers of the old opening Timeline. There
    /// is no opening cinematic any more (the last core arms the escape without cutting), so they do
    /// nothing. Goes with the Timeline, its receiver and <see cref="EscapeBeat"/> once the scene no
    /// longer carries them.
    /// </summary>
    public void OnBeat(EscapeBeat beat) { }

    // ── Shots ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Puts <paramref name="shot"/> on the air and takes every other shot of the escape off, on the
    /// same frame: a hard cut, with nothing of the player's own view in between. With no shot, the
    /// one on the air stays.
    /// </summary>
    private void CutTo(EscapeShotCamera shot, Transform lookTarget = null)
    {
        if (shot == null) return;

        shot.GoLive(lookTarget);
        foreach (EscapeShotCamera other in Shots())
        {
            if (other != null && other != shot) other.Release();
        }
    }

    private void ReleaseShots()
    {
        foreach (EscapeShotCamera shot in Shots())
        {
            if (shot != null) shot.Release();
        }
    }

    private IEnumerable<EscapeShotCamera> Shots()
    {
        yield return slamShot;
        yield return eyesShot;
        yield return chargeShot;
        yield return gateShot;
        yield return dustShot;
    }

    /// <summary>
    /// The slam's security camera is off the air: the gameplay HUD comes back, and the security
    /// camera's own fog gives way to the reveal's (or to none). Safe to call twice.
    /// </summary>
    private void LeaveSlamShot()
    {
        CinematicState.SetHudHidden(false);
        if (config.SlamShotFog != null && shotFogPushed == config.SlamShotFog) PushShotFog(config.RevealShotFog);
    }

    /// <summary>A shot's own fog, on top of the escape's while the shot is up. Popped with the rest
    /// of the cinematic (<see cref="TearDownCinematic"/>) — except the ending's, which stays behind
    /// the win screen with its shot.</summary>
    private void PushShotFog(SO_VisionFogConfig fog)
    {
        PopShotFog();
        if (fog == null) return;

        shotFogController = FindAnyObjectByType<VisionRangeController>();
        if (shotFogController == null) return;

        shotFogPushed = fog;
        shotFogController.PushConfig(shotFogPushed);
    }

    private void PopShotFog()
    {
        if (shotFogController != null && shotFogPushed != null) shotFogController.PopConfig(shotFogPushed);
        shotFogController = null;
        shotFogPushed = null;
    }

    // ── Player ──────────────────────────────────────────────────────────────

    private Vector3 PlayerPosition()
    {
        Transform player = PlayerRegistry.CurrentTransform;
        if (player != null) return player.position;
        return stage.playerSpot != null ? stage.playerSpot.position : transform.position;
    }

    // The Nemesis never starts nearer to the player than this when the ending is rewound (m).
    private const float MinPursuerGap = 1.5f;

    /// <summary>The flat direction of the corridor towards the gate, from where the chase starts:
    /// the way the player runs through it.</summary>
    private Vector3 GateAxis(PlayerStateManager player)
    {
        Vector3 axis = Vector3.zero;

        if (stage.endGate != null)
        {
            Vector3 from = stage.playerSpot != null ? stage.playerSpot.position
                         : player != null ? player.transform.position
                         : Vector3.zero;
            axis = Flat(stage.endGate.transform.position - from);
        }

        if (axis.sqrMagnitude < 0.0001f && player != null) axis = Flat(player.transform.forward);
        return axis.sqrMagnitude > 0.0001f ? axis.normalized : Vector3.forward;
    }

    private static Vector3 OnPlayerFloor(Vector3 point, PlayerStateManager player)
    {
        point.y = player.transform.position.y;
        return point;
    }

    /// <summary>
    /// Puts the Nemesis behind the player where it has to start to reach its stop mark a beat after
    /// the gate lands, and sends it running. Worked back from the landing: the player is clear of
    /// the gate after the run-up plus the slam clearance at their sprint, and the gate lands
    /// <see cref="SO_EscapeSequenceConfig.GateSlamSeconds"/> later.
    /// </summary>
    private void PlacePursuerForEnding(bool hasNemesis, Vector3 axis, Vector3 playerStart, float playerSpeed)
    {
        if (!hasNemesis) return;

        float landsIn = (config.EndingRunUpDistance + config.EndingSlamClearance) / playerSpeed +
                        config.GateSlamSeconds;
        float arrivesIn = Mathf.Max(0.1f, landsIn + config.EndingNemesisArrivalDelay);

        Vector3 stop = stage.nemesisGateStop.position;
        float playerToStop = Vector3.Dot(stop - playerStart, axis);
        float distance = Mathf.Max(actor.RunSpeed * arrivesIn, playerToStop + MinPursuerGap);

        actor.WarpTo(stop - axis * distance, Quaternion.LookRotation(axis).eulerAngles.y);
        actor.RunTo(stage.nemesisGateStop);
    }

    private void PauseModuleTicks()
    {
        if (moduleTicksPaused || !ModuleManager.Exists) return;

        ModuleManager.Instance.PauseTicking();
        moduleTicksPaused = true;
    }

    // A new session resets the pause count on its own; this only balances the one taken above.
    private void ResumeModuleTicks()
    {
        if (!moduleTicksPaused) return;
        moduleTicksPaused = false;

        if (ModuleManager.Exists) ModuleManager.Instance.ResumeTicking();
    }

    private static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v;
    }

    private static float HorizontalGap(Vector3 a, Vector3 b) => Flat(a - b).magnitude;

    private static void PlaySound(string soundId, Vector3 position)
    {
        if (!string.IsNullOrWhiteSpace(soundId) && AudioManager.Exists)
            AudioManager.Instance.PlaySFX(soundId, position);
    }

    // ── Sequences ───────────────────────────────────────────────────────────

    // The reveal, the ending and the Nemesis's release after a restart never overlap, so they share
    // one token: starting one cancels whatever was left of the last.
    private CancellationToken NewSequenceToken()
    {
        CancelSequence();
        sequenceCts = CancellationTokenSource.CreateLinkedTokenSource(this.GetCancellationTokenOnDestroy());
        return sequenceCts.Token;
    }

    private void CancelSequence()
    {
        sequenceCts?.Cancel();
        sequenceCts?.Dispose();
        sequenceCts = null;
    }

    // ── Cinematic state ─────────────────────────────────────────────────────

    /// <summary>Freezes the player, hides nothing else, and makes every camera change a hard cut.</summary>
    private void BeginCinematic()
    {
        PlayerStateManager player = PlayerRegistry.Current;

        // Only taken when free, and only then given back: a player already disabled by something
        // else (a capture, the wake-up) must not be released by this cinematic.
        if (player != null && !player.IsDisabled)
        {
            player.IsDisabled = true;
            lockedPlayer = player;
        }

        CinematicState.Begin(config.Skippable, config.SkipPromptText);

        // The fog is measured from the shot, not from the player standing somewhere off camera, so
        // the cinematic carries the same fog as the gameplay it cuts to (WIR-040).
        fogCentre = FindAnyObjectByType<VisionRangeController>();
        fogCentreTarget = Camera.main != null ? Camera.main.transform : null;
        if (fogCentre != null && fogCentreTarget != null) fogCentre.SetCentreOverride(fogCentreTarget);

        // A cinematic that starts right after another (the test key) finds the last one's blend
        // still on its way back: that one is cancelled, and the blend saved before it — the
        // gameplay one — is the one kept.
        if (blendRestore != null)
        {
            StopCoroutine(blendRestore);
            blendRestore = null;
            brainOverridden = brain != null;
        }

        // Every cut in the script is a cut, including the ones into and out of each shot.
        if (!brainOverridden) brain = CinemachineBrain.ActiveBrainCount > 0 ? CinemachineBrain.GetActiveBrain(0) : null;
        if (brain != null && !brainOverridden)
        {
            previousBlend = brain.DefaultBlend;
            brainOverridden = true;
        }
        if (brain != null) brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);
    }

    private void EndCinematic() => TearDownCinematic(releasePlayer: true);

    private void TearDownCinematic(bool releasePlayer)
    {
        CinematicState.End();
        ReleaseFogCentre();
        PopShotFog();

        if (releasePlayer && lockedPlayer != null) lockedPlayer.IsDisabled = false;
        lockedPlayer = null;

        // Put back two frames later, when the brain has already made the cut back to gameplay.
        if (brainOverridden && brain != null) blendRestore = StartCoroutine(RestoreBlendLater(brain, previousBlend));
        brainOverridden = false;
    }

    /// <summary>
    /// Moves the fog's centre off the shot's camera onto <paramref name="target"/> for the rest of
    /// the cinematic: the fog is measured from each pixel to the centre, so the target stands in a
    /// clear bubble and everything else, the camera's surroundings included, goes into the fog.
    /// Released like the camera's (<see cref="ReleaseFogCentre"/>).
    /// </summary>
    private void CentreFogOn(Transform target)
    {
        if (fogCentre == null || target == null) return;

        fogCentre.ClearCentreOverride(fogCentreTarget);
        fogCentreTarget = target;
        fogCentre.SetCentreOverride(target);
    }

    private void ReleaseFogCentre()
    {
        if (fogCentre != null) fogCentre.ClearCentreOverride(fogCentreTarget);
        fogCentre = null;
        fogCentreTarget = null;
    }

    private IEnumerator RestoreBlendLater(CinemachineBrain target, CinemachineBlendDefinition blend)
    {
        yield return null;
        yield return null;
        if (target != null) target.DefaultBlend = blend;
        blendRestore = null;
    }
}
