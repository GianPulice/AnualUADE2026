using UnityEngine;

/// <summary>
/// Everything the outdoor storm does, in one asset: how often lightning strikes, how a flash looks
/// over time, how far it opens the vision fog, and the rain and thunder heard outside. Read by
/// <see cref="StormController"/>; where the storm is on is decided by <see cref="StormZone"/>
/// volumes in the scene (Zona 1 and Zona 3 — Zona 2 is underground).
///
/// One number drives a flash: the <see cref="FlashCurve"/> value, times the strike's strength.
/// The light, the exposure and the fog all read that same number on the same frame, so they can
/// never drift apart — the fog opens exactly as long and as fast as the light shines.
///
/// Distance: every burst rolls a distance from 0 (overhead) to 1 (far away). A near strike is
/// brighter, its thunder comes sooner and louder; a far one is dimmer, later and quieter.
/// </summary>
[CreateAssetMenu(fileName = "SO_StormConfig", menuName = "WIRED/Environment/Storm Config")]
public class SO_StormConfig : ScriptableObject
{
    [Header("Master switch")]
    [Tooltip("Turns the whole storm off: no rain, no lightning, no thunder, fog untouched. Works " +
             "live in Play.")]
    [SerializeField] private bool stormEnabled = true;

    [Header("Strikes")]
    [Tooltip("Seconds between the end of one burst and the start of the next (random in range).")]
    [SerializeField] private Vector2 burstInterval = new Vector2(14f, 35f);

    [Tooltip("Seconds of calm after the storm switches on (entering a storm zone) before the first " +
             "burst can happen, so walking outside never flashes on the same frame.")]
    [SerializeField] private Vector2 firstBurstDelay = new Vector2(4f, 10f);

    [Tooltip("Flashes in one burst (random, inclusive). Real lightning often flickers 2-3 times.")]
    [SerializeField] private Vector2Int strikesPerBurst = new Vector2Int(1, 3);

    [Tooltip("Seconds of dark between two flashes of the same burst (random in range).")]
    [SerializeField] private Vector2 strikeGap = new Vector2(0.06f, 0.3f);

    [Header("Flash")]
    [Tooltip("Seconds one flash lasts, from the first frame to back at zero.")]
    [Min(0.05f)] [SerializeField] private float flashDuration = 0.7f;

    [Tooltip("Flash intensity (0..1) over the flash's normalized time (0..1). Fast attack, a " +
             "re-strike bump, slow tail. Must start and end at 0.")]
    [SerializeField] private AnimationCurve flashCurve = new AnimationCurve(
        new Keyframe(0f, 0f), new Keyframe(0.03f, 1f), new Keyframe(0.12f, 0.3f),
        new Keyframe(0.2f, 0.85f), new Keyframe(1f, 0f));

    [Tooltip("Strength of the farthest strike, relative to one overhead (1).")]
    [Range(0f, 1f)] [SerializeField] private float farStrength = 0.4f;

    [Header("Vision fog")]
    [Tooltip("Vision fog clear-range multiplier at a full-strength flash (curve 1, overhead). " +
             "Big enough that the fog starts past the far walls: the player sees everything.")]
    [Min(1f)] [SerializeField] private float fogScalePeak = 15f;

    [Header("Light")]
    [Tooltip("Intensity added to the flash light at full strength (on top of the light's own).")]
    [Min(0f)] [SerializeField] private float lightPeakIntensity = 2.5f;

    [Tooltip("Colour of the flash light while it flashes.")]
    [SerializeField] private Color lightColor = new Color(0.78f, 0.86f, 1f);

    [Header("Exposure")]
    [Tooltip("EV added to the picture at full strength. Added on top of the player's Brightness " +
             "setting, never written over it.")]
    [Min(0f)] [SerializeField] private float exposureBoost = 1.2f;

    [Header("Thunder")]
    [Tooltip("Thunder one-shots; one random clip per burst. Empty = silent lightning.")]
    [SerializeField] private AudioClip[] thunderClips = new AudioClip[0];

    [Tooltip("Seconds from the flash to its thunder: x = overhead, y = farthest.")]
    [SerializeField] private Vector2 thunderDelay = new Vector2(0.15f, 3f);

    [Tooltip("Thunder volume: x = overhead, y = farthest.")]
    [SerializeField] private Vector2 thunderVolume = new Vector2(1f, 0.35f);

    [Tooltip("Random pitch range per thunder, so repeats of the same clip don't sound identical.")]
    [SerializeField] private Vector2 thunderPitch = new Vector2(0.9f, 1.05f);

    [Header("Rain")]
    [Tooltip("Looping rain bed. The rain is heard, not seen: few windows show outside.")]
    [SerializeField] private AudioClip rainLoop;

    [Range(0f, 1f)] [SerializeField] private float rainVolume = 0.6f;

    [Tooltip("Seconds the rain takes to fade in or out when the storm switches on or off.")]
    [Min(0f)] [SerializeField] private float rainFade = 2.5f;

    public bool StormEnabled            => stormEnabled;
    public Vector2 BurstInterval        => burstInterval;
    public Vector2 FirstBurstDelay      => firstBurstDelay;
    public Vector2Int StrikesPerBurst   => strikesPerBurst;
    public Vector2 StrikeGap            => strikeGap;
    public float FlashDuration          => flashDuration;
    public AnimationCurve FlashCurve    => flashCurve;
    public float FarStrength            => farStrength;
    public float FogScalePeak           => fogScalePeak;
    public float LightPeakIntensity     => lightPeakIntensity;
    public Color LightColor             => lightColor;
    public float ExposureBoost          => exposureBoost;
    public AudioClip[] ThunderClips     => thunderClips;
    public Vector2 ThunderDelay         => thunderDelay;
    public Vector2 ThunderVolume        => thunderVolume;
    public Vector2 ThunderPitch         => thunderPitch;
    public AudioClip RainLoop           => rainLoop;
    public float RainVolume             => rainVolume;
    public float RainFade               => rainFade;

    private void OnValidate()
    {
        if (burstInterval.y < burstInterval.x) burstInterval.y = burstInterval.x;
        if (firstBurstDelay.y < firstBurstDelay.x) firstBurstDelay.y = firstBurstDelay.x;
        strikesPerBurst.x = Mathf.Max(1, strikesPerBurst.x);
        if (strikesPerBurst.y < strikesPerBurst.x) strikesPerBurst.y = strikesPerBurst.x;
        if (strikeGap.y < strikeGap.x) strikeGap.y = strikeGap.x;
        if (thunderPitch.y < thunderPitch.x) thunderPitch.y = thunderPitch.x;
    }
}
