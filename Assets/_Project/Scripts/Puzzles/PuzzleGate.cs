using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Portón que se abre — sube el hijo "Door" y a la vez lleva su escala Z a openScaleZ — cuando un puzzle dado se marca como
/// completado en <see cref="PuzzleStateManager"/>. Un mismo prefab se reutiliza por escena
/// cambiando sólo el <c>puzzleId</c> en el inspector.
///
/// Con <c>opensOnPuzzleCompleted</c> apagado el puzzle no lo abre: lo abre otro sistema con
/// <see cref="Open"/>, cuando le sirva (el portón del escape lo abre la secuencia durante la
/// persecución). La duración es siempre openDuration: el sonido está cortado a ella.
///
/// El escape también lo cierra: <see cref="CloseImmediate"/> lo deja cerrado al instante cuando la
/// persecución vuelve a empezar, y <see cref="SlamShutAsync"/> lo deja caer en la cara del Nemesis
/// en el plano final.
/// </summary>
public class PuzzleGate : MonoBehaviour
{
    [SerializeField, PuzzleId] private string puzzleId;

    [Tooltip("Se abre solo cuando se completa su puzzle. Apagado = lo abre otro sistema con Open " +
             "(el portón del escape: lo va abriendo la secuencia mientras dura la persecución).")]
    [SerializeField] private bool opensOnPuzzleCompleted = true;

    // Con el portón abierto el hijo "Door" sube openHeight y su escala Z llega a openScaleZ, las
    // dos cosas a la vez sobre la misma curva y en openDuration segundos.
    [Header("Apertura")]
    [Tooltip("Cuánto sube el hijo \"Door\" (en su espacio local) con el portón abierto.")]
    [SerializeField] private float openHeight = 3f;
    [Tooltip("Escala Z final del hijo \"Door\" con el portón abierto. X e Y no se tocan.")]
    [SerializeField] private float openScaleZ = 4f;
    [Tooltip("Segundos que tarda en abrir. Posición, escala y el sonido de apertura van juntos: " +
             "si se cambia, hay que cambiar el sonido.")]
    [SerializeField, Min(0.01f)] private float openDuration = 7f;

    [Header("Nemesis")]
    [Tooltip("Corta el NavMesh mientras el portón está cerrado, y se apaga cuando termina de abrir: " +
             "así el Nemesis pasa con el portón abierto y no con el portón cerrado.\n\n" +
             "Para que sirva, la hoja (el hijo \"Door\") lleva un NavMeshModifier con Ignore From " +
             "Build: si no, el NavMesh se hornea con el portón cerrado y el hueco no existe nunca, " +
             "abierto o no (14/12/2026: el Nemesis quedó trabado en la AccessDoor del SP3). Cambiarlo " +
             "pide rehornear.\n\nVacío = el Nemesis no se entera del portón.")]
    [SerializeField] private NavMeshObstacle closedNavBlock;

    // Id del SO_SoundData registrado en el AudioManager (mismo nombre del asset). Si se renombra
    // el asset hay que actualizar esta constante — un typo compila igual y el AudioManager loguea
    // "no hay sonido con id X" sin reproducir nada.
    private const string OpenSoundId = "sfx_porton_abriendose";

    private Transform door;
    private AnimationCurve openCurve;
    private Vector3 closedLocalPosition;
    private Vector3 closedLocalScale;
    private CancellationTokenSource openCts;

    private void Awake()
    {
        // Convención: la puerta que se mueve es el hijo llamado "Door" del prefab. Si no existe,
        // el propio transform funciona como fallback para configuraciones planas.
        Transform child = transform.Find("Door");
        door = child != null ? child : transform;

        openCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        closedLocalPosition = door.localPosition;
        closedLocalScale = door.localScale;
    }

    private void Start()
    {
        // Puerta ya abierta por checkpoint o re-entrada: sin animación, directo al final.
        if (PuzzleStateManager.Exists &&
            PuzzleStateManager.Instance.IsPuzzleCompleted(puzzleId))
        {
            door.localPosition = OpenPosition();
            door.localScale = OpenScale();
            SetNavBlocked(false);
        }
    }

    /// <summary>The Nemesis's way through: shut while the leaf is down or moving, open once it is up.</summary>
    private void SetNavBlocked(bool blocked)
    {
        if (closedNavBlock != null) closedNavBlock.enabled = blocked;
    }

    private void OnEnable()
    {
        PuzzleStateManager.OnPuzzleCompleted += HandlePuzzleCompleted;
        PuzzleCaptureRestart.Restarted += HandlePuzzleRestarted;
    }

    private void OnDisable()
    {
        PuzzleStateManager.OnPuzzleCompleted -= HandlePuzzleCompleted;
        PuzzleCaptureRestart.Restarted -= HandlePuzzleRestarted;
    }

    /// <summary>
    /// The puzzle that opened this gate starts over (a capture took its reward): the gate is shut
    /// again, silently and at once, and opens when the puzzle is solved anew. The player is being
    /// put back at a checkpoint when this runs, so nobody watches it fall.
    /// </summary>
    private void HandlePuzzleRestarted(string restartedId)
    {
        if (!opensOnPuzzleCompleted || restartedId != puzzleId) return;
        CloseImmediate();
    }

    private void OnDestroy() => CancelMotion();

    /// <summary>Seconds the opening takes, sound included. Whoever times the gate from outside
    /// schedules around this; it is not theirs to change, the sound is cut to it.</summary>
    public float OpenDuration => openDuration;

    private void HandlePuzzleCompleted(string completedId)
    {
        if (!opensOnPuzzleCompleted || completedId != puzzleId) return;
        Open();
    }

    /// <summary>
    /// Plays the opening: the sound and the door together, over <see cref="OpenDuration"/>. Once:
    /// a gate that is opening or open ignores it.
    /// </summary>
    public void Open()
    {
        if (door == null || openCts != null) return;

        openCts = CancellationTokenSource.CreateLinkedTokenSource(this.GetCancellationTokenOnDestroy());
        OpenAsync(openDuration, openCts.Token).Forget();
    }

    // Scaled time on purpose: a gameplay wait, it freezes with the pause menu like the rest of the
    // level. The only cancel is the gate going away.
    private async UniTaskVoid OpenAsync(float seconds, CancellationToken token)
    {
        // Sonido 3D anclado en la posición del portón — mismo patrón que DoorInteractable.
        // Requiere que el root del prefab y el hijo Door estén alineados con el mesh visible.
        if (AudioManager.Exists)
            AudioManager.Instance.PlaySFX(OpenSoundId, transform.position);

        // Posición y escala comparten el mismo t: arrancan y terminan juntas.
        Vector3 fromPosition = door.localPosition;
        Vector3 toPosition = OpenPosition();
        Vector3 fromScale = door.localScale;
        Vector3 toScale = OpenScale();

        float elapsed = 0f;
        while (elapsed < seconds)
        {
            await UniTask.Yield(PlayerLoopTiming.Update, token);
            elapsed += Time.deltaTime;
            float t = openCurve.Evaluate(Mathf.Clamp01(elapsed / seconds));
            door.localPosition = Vector3.LerpUnclamped(fromPosition, toPosition, t);
            door.localScale = Vector3.LerpUnclamped(fromScale, toScale, t);
        }

        door.localPosition = toPosition;
        door.localScale = toScale;
        SetNavBlocked(false);
    }

    /// <summary>
    /// Shut at once and silent, as the scene has it, so that <see cref="Open"/> can play again —
    /// for a chase that starts over (the escape, after a capture). Cuts an opening in progress.
    /// </summary>
    public void CloseImmediate()
    {
        CancelMotion();
        SetNavBlocked(true);
        if (door == null) return;

        door.localPosition = closedLocalPosition;
        door.localScale = closedLocalScale;
    }

    /// <summary>
    /// Drops the gate shut from wherever it is — open, or still opening — slow off the top and
    /// fastest at the floor, like something heavy falling. Completes on the frame it hits. Once
    /// down it stays down: a later <see cref="Open"/> is ignored. No sound of its own: whoever drops
    /// it decides what the impact sounds like.
    /// </summary>
    public async UniTask SlamShutAsync(float seconds, CancellationToken token)
    {
        CancelMotion();
        SetNavBlocked(true);
        if (door == null) return;

        // Kept as the gate's motion, so a late Open (the escape's own schedule) finds it taken.
        openCts = CancellationTokenSource.CreateLinkedTokenSource(token, this.GetCancellationTokenOnDestroy());
        CancellationToken slamToken = openCts.Token;

        Vector3 fromPosition = door.localPosition;
        Vector3 fromScale = door.localScale;

        float elapsed = 0f;
        while (elapsed < seconds)
        {
            await UniTask.Yield(PlayerLoopTiming.Update, slamToken);
            elapsed += Time.deltaTime;

            // Squared: gravity. The gate barely moves at first and arrives at full speed.
            float t = Mathf.Clamp01(elapsed / seconds);
            t *= t;
            door.localPosition = Vector3.LerpUnclamped(fromPosition, closedLocalPosition, t);
            door.localScale = Vector3.LerpUnclamped(fromScale, closedLocalScale, t);
        }

        door.localPosition = closedLocalPosition;
        door.localScale = closedLocalScale;
    }

    private void CancelMotion()
    {
        openCts?.Cancel();
        openCts?.Dispose();
        openCts = null;
    }

    private Vector3 OpenPosition() => closedLocalPosition + Vector3.up * openHeight;

    private Vector3 OpenScale() =>
        new Vector3(closedLocalScale.x, closedLocalScale.y, openScaleZ);
}
