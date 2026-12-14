using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The storm outside: it rains all the time, and every so often lightning lights everything for
/// an instant. During a flash the vision fog opens and the player sees the whole place; when the
/// flash ends the fog is back. Active only while the player stands in a <see cref="StormZone"/>.
///
/// ── ONE NUMBER PER FRAME ────────────────────────────────────────────────
/// Every frame computes a single flash value (<see cref="Envelope"/>: the config's curve times the
/// strike's strength) and hands that same value to the light, the exposure and the fog. Nothing
/// has a lerp or a timer of its own, so they cannot drift: the fog opens and closes exactly with
/// the light. This runs in Update; <see cref="VisionRangeController"/> folds the fog multiplier in
/// its LateUpdate (execution order 100), so all three land on the same rendered frame.
///
/// ── NOTHING TO REMEMBER, NOTHING TO RESTORE ─────────────────────────────
/// The storm never overwrites a value somebody else owns, so it never has to put one back:
///   - Fog: its own entry in the controller's per-owner scale (cleared on disable; a destroyed
///     owner is dropped by the controller itself).
///   - Exposure: its own global Volume, created at runtime with a profile that exists only in
///     memory. Its weight is the flash; its postExposure is the player's Brightness exposure (read,
///     never written) plus the boost, so the blend adds the boost on top of whatever the player
///     chose. Weight 0 = the picture is exactly as without the storm. The project's Global Volume
///     — where <see cref="PostProcessSettingsApplier"/> writes Brightness — is never touched; a
///     "remember the original and write it back" scheme there would undo a Brightness change made
///     in the pause menu during a flash.
///   - Light: meant to be a dedicated light (intensity 0, or off, in the scene). Its own values are
///     still cached on enable and written back on disable, so pointing it at a shared light by
///     mistake does not leave that light changed.
///
/// Time: scaled (Time.deltaTime). The pause menu sets timeScale 0, so a flash freezes with the game
/// instead of finishing behind the menu; audio pauses through AudioListener.pause.
///
/// Cinematics: no new burst starts while <see cref="CinematicState.IsPlaying"/>, and the fog part
/// of a flash already running is held back — a cinematic's fog is framed for its shot (same rule as
/// <see cref="EscapeAlarmLights"/>).
/// </summary>
[DisallowMultipleComponent]
public class StormController : MonoBehaviour
{
    [SerializeField] private SO_StormConfig config;

    [Tooltip("The light that flashes: a Directional dedicated to the storm, intensity 0 in the scene. " +
             "Optional — without it the flash is fog + exposure only.")]
    [SerializeField] private Light flashLight;

    [Tooltip("Mixer group for rain and thunder. Empty = AudioManager's Ambience group.")]
    [SerializeField] private AudioMixerGroup output;

    [Tooltip("Priority of the runtime exposure Volume. Above the project's Global Volume (0).")]
    [SerializeField] private float exposureVolumePriority = 100f;

    private struct PendingThunder
    {
        public float delay;
        public float volume;
    }

    private const int ThunderVoices = 2;

    // Zones: the storm is on while the player is inside at least one.
    private int zoneCount;

    // Strike sequencing. flashTime < 0 = no flash running.
    private float burstTimer;
    private float gapTimer;
    private float flashTime = -1f;
    private float strength;
    private int strikesLeft;

    private float lastEnvelope;

    // Fog.
    private VisionRangeController fog;

    // Exposure.
    private Volume exposureVolume;
    private VolumeProfile exposureProfile;
    private ColorAdjustments exposureColor;
    private ColorAdjustments brightnessColor;
    private bool brightnessLookedUp;

    // Light, as the scene left it.
    private float lightBaseIntensity;
    private Color lightBaseColor;
    private bool lightBaseEnabled;
    private bool lightCached;

    // Audio.
    private AudioSource rainSource;
    private readonly AudioSource[] thunderSources = new AudioSource[ThunderVoices];
    private int nextThunderVoice;
    private readonly List<PendingThunder> pendingThunder = new List<PendingThunder>();
    private float rainLevel;

    /// <summary>The player is in a storm zone: rain on, lightning scheduled.</summary>
    public bool IsActive => zoneCount > 0;

    /// <summary>The flash value applied on the last frame (0 = no flash).</summary>
    public float Envelope => lastEnvelope;

    // ── Zones ───────────────────────────────────────────────────────────────

    public void EnterZone()
    {
        zoneCount++;
        if (zoneCount == 1 && config != null && flashTime < 0f && strikesLeft == 0)
            burstTimer = RandomIn(config.FirstBurstDelay);
    }

    public void ExitZone()
    {
        zoneCount = Mathf.Max(0, zoneCount - 1);

        // A flash already lit finishes (cutting it would pop); the rest of its burst is dropped.
        if (zoneCount == 0) strikesLeft = 0;
    }

    // ── Lifecycle ───────────────────────────────────────────────────────────

    private void Awake()
    {
        CreateExposureVolume();
        CreateAudioSources();
    }

    private void OnEnable()
    {
        if (flashLight != null && !lightCached)
        {
            lightBaseIntensity = flashLight.intensity;
            lightBaseColor = flashLight.color;
            lightBaseEnabled = flashLight.enabled;
            lightCached = true;
        }
    }

    private void OnDisable()
    {
        Silence();

        if (flashLight != null && lightCached)
        {
            flashLight.intensity = lightBaseIntensity;
            flashLight.color = lightBaseColor;
            flashLight.enabled = lightBaseEnabled;
            lightCached = false;
        }
    }

    private void OnDestroy()
    {
        // The profile lives only in memory; it would leak without this.
        if (exposureProfile != null) Destroy(exposureProfile);
    }

    private void Update()
    {
        if (config == null) return;

        // Switched off from the config: everything back to calm once, then nothing at all. Checked
        // every frame so the toggle also works live in Play.
        if (!config.StormEnabled)
        {
            if (!silenced) Silence();
            return;
        }

        if (silenced)
        {
            silenced = false;
            if (IsActive) burstTimer = RandomIn(config.FirstBurstDelay);
        }

        float dt = Time.deltaTime;
        ResolveOutput();
        UpdateRain(dt);
        UpdateThunder(dt);
        UpdateStrikes(dt);

        float envelope = flashTime >= 0f
            ? Mathf.Clamp01(config.FlashCurve.Evaluate(flashTime / config.FlashDuration)) * strength
            : 0f;

        // Skip the writes on calm frames, but always write the frame that returns to zero.
        if (envelope > 0f || lastEnvelope > 0f) ApplyEnvelope(envelope);
        lastEnvelope = envelope;
    }

    // Stops every effect at once: no flash, no thunder on its way, no rain, fog / exposure / light
    // back to how they are without the storm. Zone counting is kept, so turning the storm back on
    // inside a zone resumes it.
    private bool silenced;

    private void Silence()
    {
        flashTime = -1f;
        strikesLeft = 0;
        pendingThunder.Clear();
        rainLevel = 0f;
        if (rainSource != null) rainSource.Stop();

        ApplyEnvelope(0f);
        if (fog != null) fog.ClearVisionScale(this);
        lastEnvelope = 0f;
        silenced = true;
    }

    // ── Strikes ─────────────────────────────────────────────────────────────

    private void UpdateStrikes(float dt)
    {
        if (flashTime >= 0f)
        {
            flashTime += dt;
            if (flashTime < config.FlashDuration) return;

            flashTime = -1f;
            if (strikesLeft > 0) gapTimer = RandomIn(config.StrikeGap);
            else burstTimer = RandomIn(config.BurstInterval);
            return;
        }

        if (strikesLeft > 0)
        {
            gapTimer -= dt;
            if (gapTimer <= 0f) StartStrike();
            return;
        }

        // The clock holds through cinematics instead of firing the moment one ends.
        if (!IsActive || CinematicState.IsPlaying) return;

        burstTimer -= dt;
        if (burstTimer <= 0f) StartBurst();
    }

    private void StartBurst()
    {
        // 0 = overhead, 1 = far away: one roll ties the flash, the thunder's delay and its volume.
        float distance = UnityEngine.Random.value;
        strength = Mathf.Lerp(1f, config.FarStrength, distance);

        Vector2Int count = config.StrikesPerBurst;
        strikesLeft = UnityEngine.Random.Range(count.x, count.y + 1);

        QueueThunder(distance);
        StartStrike();
    }

    private void StartStrike()
    {
        strikesLeft--;
        flashTime = 0f;
    }

    // ── Applying one flash value ────────────────────────────────────────────

    private void ApplyEnvelope(float envelope)
    {
        ApplyFog(envelope);
        ApplyExposure(envelope);
        ApplyLight(envelope);
    }

    private void ApplyFog(float envelope)
    {
        if (fog == null) fog = FindAnyObjectByType<VisionRangeController>();
        if (fog == null) return;

        if (envelope > 0f && !CinematicState.IsPlaying)
            fog.SetVisionScale(this, 1f + (config.FogScalePeak - 1f) * envelope);
        else
            fog.ClearVisionScale(this);
    }

    private void ApplyExposure(float envelope)
    {
        if (exposureVolume == null) return;

        exposureVolume.weight = envelope;
        if (envelope <= 0f) return;

        // Weight w blends base -> (base + boost), i.e. base + boost * w: additive on top of the
        // player's Brightness, which is read here every flash in case it changed.
        exposureColor.postExposure.value = BrightnessExposure() + config.ExposureBoost;
    }

    private void ApplyLight(float envelope)
    {
        if (flashLight == null || !lightCached) return;

        float added = config.LightPeakIntensity * envelope;
        float total = lightBaseIntensity + added;
        flashLight.intensity = total;
        flashLight.color = total > 0f
            ? Color.Lerp(lightBaseColor, config.LightColor, added / total)
            : lightBaseColor;
        flashLight.enabled = lightBaseEnabled || envelope > 0f;
    }

    private float BrightnessExposure()
    {
        if (!brightnessLookedUp)
        {
            brightnessLookedUp = true;
            PostProcessSettingsApplier applier = FindAnyObjectByType<PostProcessSettingsApplier>();
            if (applier != null && applier.TryGetComponent(out Volume volume))
                volume.profile.TryGet(out brightnessColor);
        }

        return brightnessColor != null && brightnessColor.postExposure.overrideState
            ? brightnessColor.postExposure.value
            : 0f;
    }

    private void CreateExposureVolume()
    {
        GameObject go = new GameObject("Storm Exposure Volume (runtime)");
        go.transform.SetParent(transform, false);

        exposureVolume = go.AddComponent<Volume>();
        exposureVolume.isGlobal = true;
        exposureVolume.priority = exposureVolumePriority;
        exposureVolume.weight = 0f;

        exposureProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        exposureProfile.name = "Storm Exposure (runtime)";

        // Only postExposure is overridden: contrast, saturation and the rest blend through from
        // the volumes below untouched.
        exposureColor = exposureProfile.Add<ColorAdjustments>();
        exposureColor.postExposure.overrideState = true;

        exposureVolume.sharedProfile = exposureProfile;
    }

    // ── Audio ───────────────────────────────────────────────────────────────

    private void CreateAudioSources()
    {
        rainSource = NewSource();
        rainSource.loop = true;
        for (int i = 0; i < ThunderVoices; i++) thunderSources[i] = NewSource();
        ResolveOutput();
    }

    private AudioSource NewSource()
    {
        AudioSource source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f; // the storm is everywhere outside, not at a point
        return source;
    }

    // Retried until it sticks: the AudioManager lives in the persistent Data scene and may not
    // exist yet on this component's Awake. Without a group the storm would bypass the SFX slider.
    private bool outputResolved;

    private void ResolveOutput()
    {
        if (outputResolved) return;

        AudioMixerGroup group = output;
        if (group == null && AudioManager.Exists) group = AudioManager.Instance.AmbienceGroup;
        if (group == null) return;

        rainSource.outputAudioMixerGroup = group;
        for (int i = 0; i < ThunderVoices; i++) thunderSources[i].outputAudioMixerGroup = group;
        outputResolved = true;
    }

    private void UpdateRain(float dt)
    {
        if (rainSource == null || config.RainLoop == null) return;

        float target = IsActive ? 1f : 0f;
        rainLevel = config.RainFade > 0f
            ? Mathf.MoveTowards(rainLevel, target, dt / config.RainFade)
            : target;

        if (rainLevel > 0f && !rainSource.isPlaying)
        {
            rainSource.clip = config.RainLoop;
            // A random start so the loop never begins on the same splash every time.
            rainSource.time = UnityEngine.Random.Range(0f, config.RainLoop.length);
            rainSource.Play();
        }

        rainSource.volume = config.RainVolume * rainLevel;
        if (rainLevel <= 0f && rainSource.isPlaying) rainSource.Stop();
    }

    private void QueueThunder(float distance)
    {
        if (config.ThunderClips == null || config.ThunderClips.Length == 0) return;

        pendingThunder.Add(new PendingThunder
        {
            delay = Mathf.Lerp(config.ThunderDelay.x, config.ThunderDelay.y, distance),
            volume = Mathf.Lerp(config.ThunderVolume.x, config.ThunderVolume.y, distance),
        });
    }

    private void UpdateThunder(float dt)
    {
        // Thunder already on its way still arrives after leaving the zone: the flash was seen.
        for (int i = pendingThunder.Count - 1; i >= 0; i--)
        {
            PendingThunder p = pendingThunder[i];
            p.delay -= dt;
            if (p.delay > 0f) { pendingThunder[i] = p; continue; }

            pendingThunder.RemoveAt(i);
            PlayThunder(p.volume);
        }
    }

    private void PlayThunder(float volume)
    {
        AudioClip[] clips = config.ThunderClips;
        AudioClip clip = clips[UnityEngine.Random.Range(0, clips.Length)];
        if (clip == null) return;

        // Round-robin voices: each has its own pitch, so a new roll never re-pitches one still
        // rumbling (PlayOneShot on a single source would).
        AudioSource voice = thunderSources[nextThunderVoice];
        nextThunderVoice = (nextThunderVoice + 1) % ThunderVoices;

        voice.Stop();
        voice.pitch = RandomIn(config.ThunderPitch);
        voice.clip = clip;
        voice.volume = volume;
        voice.Play();
    }

    private static float RandomIn(Vector2 range) => UnityEngine.Random.Range(range.x, range.y);
}
