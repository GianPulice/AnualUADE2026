using UnityEngine;

/// <summary>
/// One line of power into the Ventilation Hub board: once its sub-puzzle is solved the hatch over the
/// socket shuts, the energy fills the cable, and only then does <see cref="HubMonitorPanel"/> turn the
/// indicator (it asks <see cref="HasArrived"/>), with a short spark where the cable meets it.
///
/// The sequence plays when the puzzle is completed in front of the player
/// (<see cref="PuzzleStateManager.OnPuzzleCompleted"/>). A completed state that shows up without that
/// event is a load or a checkpoint, and is snapped to its end; a state that goes back to pending
/// reopens the hatch.
///
/// The cable renderer has one submesh per segment, ordered from the source to the indicator. The
/// hatch leaves are optional (the pump station has none) and are authored OPEN in the prefab.
/// </summary>
[DisallowMultipleComponent]
public class HubEnergyFeed : MonoBehaviour
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    [SerializeField] private SO_StabilizationPuzzleData puzzleData;

    [Tooltip("Which sub-puzzle feeds this line: index into RequiredPuzzleIds.")]
    [SerializeField, Min(0)] private int puzzleIndex;

    [Tooltip("The indicator this cable ends in. The lit cable blinks along with it.")]
    [SerializeField] private Light lamp;

    [Header("Cable")]
    [SerializeField] private Renderer cable;
    [SerializeField] private Color unpoweredColor = new Color(0.03f, 0.03f, 0.035f, 1f);
    [SerializeField, Min(0f)] private float emission = 2f;

    [Header("Hatch (optional)")]
    [SerializeField] private Transform leftLeaf;
    [SerializeField] private Transform rightLeaf;

    [Tooltip("Degrees each leaf turns around its local Z from the open pose to shut.")]
    [SerializeField] private float closeAngle = 95f;

    [Header("Timing")]
    [SerializeField, Min(0f)] private float startDelay = 0.35f;
    [SerializeField, Min(0f)] private float closeSeconds = 0.8f;
    [SerializeField, Min(0.01f)] private float travelSeconds = 0.45f;

    [Header("Arrival spark")]
    [Tooltip("Struck once when the energy reaches the indicator (ElectricSparks_Small, which does not " +
             "strike on its own). Empty = no particles.")]
    [SerializeField] private ElectricSparks spark;

    [Tooltip("How long the end of the cable crackles after the energy arrives.")]
    [SerializeField, Range(0f, 0.5f)] private float sparkSeconds = 0.4f;

    [Header("Audio")]
    [Tooltip("Played as the hatch starts to shut. Empty = silent.")]
    [SoundId]
    [SerializeField] private string closeSoundId = string.Empty;

    private MaterialPropertyBlock block;
    private Quaternion leftOpen;
    private Quaternion rightOpen;

    // Seconds since the puzzle was completed on screen; negative = no sequence running.
    private float elapsed = -1f;
    private bool soundPlayed;
    private bool sparked;

    private string PuzzleId =>
        puzzleData != null && puzzleIndex < puzzleData.RequiredPuzzleIds.Length
            ? puzzleData.RequiredPuzzleIds[puzzleIndex]
            : string.Empty;

    private bool HasHatch => leftLeaf != null || rightLeaf != null;

    private float CloseEnd => HasHatch ? startDelay + closeSeconds : startDelay;

    /// <summary>The energy reached the indicator.</summary>
    public bool HasArrived =>
        IsCompleted(PuzzleId) && (elapsed < 0f || elapsed >= CloseEnd + travelSeconds);

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        if (leftLeaf != null) leftOpen = leftLeaf.localRotation;
        if (rightLeaf != null) rightOpen = rightLeaf.localRotation;
    }

    private void OnEnable() => PuzzleStateManager.OnPuzzleCompleted += HandleCompleted;

    private void OnDisable() => PuzzleStateManager.OnPuzzleCompleted -= HandleCompleted;

    private void HandleCompleted(string id)
    {
        if (id != PuzzleId) return;
        elapsed = 0f;
        soundPlayed = false;
        sparked = false;
    }

    private void Update()
    {
        bool completed = IsCompleted(PuzzleId);
        if (!completed) elapsed = -1f;
        else if (elapsed >= 0f) elapsed += Time.deltaTime;

        bool snapped = completed && elapsed < 0f;

        float closed = !completed ? 0f
            : snapped ? 1f
            : Mathf.Clamp01((elapsed - startDelay) / Mathf.Max(closeSeconds, 0.01f));
        PoseHatch(closed * closed * (3f - 2f * closed));
        PlayCloseSound();

        float progress = !completed ? 0f
            : snapped ? 1f
            : Mathf.Clamp01((elapsed - CloseEnd) / travelSeconds);
        PaintCable(progress);
        StrikeOnArrival(progress);
    }

    // Only a sequence played on screen sparks: a load or a checkpoint has no elapsed time.
    private void StrikeOnArrival(float progress)
    {
        if (sparked || elapsed < 0f || progress < 1f) return;
        sparked = true;
        if (spark != null) spark.Strike();
    }

    private bool IsCrackling
    {
        get
        {
            float since = elapsed - CloseEnd - travelSeconds;
            return elapsed >= 0f && since >= 0f && since < sparkSeconds;
        }
    }

    private void PoseHatch(float t)
    {
        if (leftLeaf != null) leftLeaf.localRotation = leftOpen * Quaternion.Euler(0f, 0f, -closeAngle * t);
        if (rightLeaf != null) rightLeaf.localRotation = rightOpen * Quaternion.Euler(0f, 0f, closeAngle * t);
    }

    private void PlayCloseSound()
    {
        if (soundPlayed || elapsed < startDelay || !HasHatch) return;
        soundPlayed = true;
        if (AudioManager.Exists && !string.IsNullOrEmpty(closeSoundId))
            AudioManager.Instance.PlaySFX(closeSoundId, transform.position);
    }

    private void PaintCable(float progress)
    {
        if (cable == null || puzzleData == null) return;

        Color powered = IsCompleted(puzzleData.PuzzleId) ? puzzleData.StabilizedColor : puzzleData.ResolvedColor;
        bool arrived = progress >= 1f;
        // Once it has arrived the cable follows the indicator's blinking during the checks.
        bool blinkedOff = arrived && lamp != null && !lamp.enabled;

        int segments = cable.sharedMaterials.Length;
        for (int i = 0; i < segments; i++)
        {
            float position = segments > 1 ? i / (segments - 1f) : 0f;
            float glow = progress <= 0f || blinkedOff ? 0f
                : !arrived ? SegmentGlow(position, progress)
                : IsCrackling && position > 0.6f ? CrackleGlow()
                : 1f;

            // Per slot, reading it back first: ItemProximityHighlight writes the same renderers.
            cable.GetPropertyBlock(block, i);
            block.SetColor(BaseColorId, Color.Lerp(unpoweredColor, powered, glow));
            block.SetColor(EmissionColorId, powered * (glow * emission));
            cable.SetPropertyBlock(block, i);
        }
    }

    /// <summary>
    /// The cable filling up while the energy travels.
    /// <paramref name="position"/>: where this piece of cable is, 0 = source, 1 = indicator.
    /// <paramref name="progress"/>: 0..1 of the travel time (travelSeconds).
    /// Returns how lit the piece is, 0 = dark, 1 = full.
    /// </summary>
    private static float SegmentGlow(float position, float progress)
    {
        // A short soft front, so ten pieces do not read as ten steps.
        const float front = 0.15f;
        return Mathf.Clamp01((progress * (1f + front) - position) / front);
    }

    // The end of the cable stuttering, over-bright, while it sparks.
    private float CrackleGlow() => Mathf.PerlinNoise(elapsed * 38f, 0.37f) > 0.48f ? 1.6f : 0.2f;

    private static bool IsCompleted(string id) =>
        !string.IsNullOrWhiteSpace(id) && PuzzleStateManager.Exists &&
        PuzzleStateManager.Instance.IsPuzzleCompleted(id);
}
