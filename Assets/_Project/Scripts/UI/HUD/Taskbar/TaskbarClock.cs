using TMPro;
using UnityEngine;

/// <summary>
/// The tray clock of the Architect's taskbar: a diegetic time, not the PC's. It starts at
/// <see cref="clockStart"/> (1 AM) when the level loads and moves with the module countdown's time
/// (DEVICE.EXE): real seconds, still running with the ledger open, stopped only while the
/// ModuleManager stops the countdown (pause menu, cinematics, reading a document). Reaching a
/// zone for the first time moves it on to the zone's arrival time if it is behind (02:00 for zone 2,
/// <see cref="AdvanceTo"/>). <see cref="Now"/> is the same time for everything else that stamps the
/// Architect's screen (his comments, the ledger, the security cameras' burnt-in clock).
/// </summary>
public class TaskbarClock : MonoBehaviour
{
    private const string DefaultStart = "01:00:00";

    [Tooltip("Time of day when the level loads: HH:MM or HH:MM:SS.")]
    [SerializeField] private string clockStart = DefaultStart;

    [SerializeField] private TMP_Text clockText;

    private static float startSeconds = TaskbarText.ParseClock(DefaultStart);

    // Seconds this level has run on the countdown's terms (see the summary), from when its HUD came
    // up. Counted here, not taken from Time.time: the inventory sets timeScale to 0 and the countdown
    // keeps going, so a scaled clock would fall behind DEVICE.EXE every time the ledger is opened.
    // LevelUI, and this clock with it, comes back with every level, so the level starts at clockStart.
    private static float elapsed;

    // A loaded run's clock (seconds of the day when it was saved), taken by the next clock to wake;
    // negative = none, the level starts at clockStart.
    private static float resumeSeconds = -1f;
    private string written;

    /// <summary>The Architect's clock now, "HH:MM".</summary>
    public static string Now => TaskbarText.Clock(startSeconds, elapsed);

    /// <summary>The Architect's clock now, in seconds of the day (01:00 = 3600): format it with
    /// <c>TaskbarText.Clock(0, seconds)</c>. The ledger keeps this as the time an item was retrieved.</summary>
    public static float NowSeconds => startSeconds + elapsed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        startSeconds = TaskbarText.ParseClock(DefaultStart);
        elapsed = 0f;
        resumeSeconds = -1f;
    }

    /// <summary>A run loaded from a save: the next level's clock carries on from <paramref name="clockSeconds"/>
    /// instead of starting at clockStart, so times in the ledger never go backwards.</summary>
    public static void ResumeAt(float clockSeconds) => resumeSeconds = clockSeconds;

    /// <summary>Moves the clock forward to <paramref name="clockSeconds"/> (seconds of the day) if it
    /// is behind; never back. Time passes inside: a zone reached for the first time is reached at its
    /// hour (<see cref="SO_ZoneDefinition.ArrivalClockSeconds"/>).</summary>
    public static void AdvanceTo(float clockSeconds)
    {
        float behind = clockSeconds - NowSeconds;
        if (behind > 0f) startSeconds += behind;
    }

    private void Awake()
    {
        startSeconds = resumeSeconds >= 0f ? resumeSeconds : TaskbarText.ParseClock(clockStart);
        resumeSeconds = -1f;
        elapsed = 0f;
    }

    private void Update()
    {
        bool stopped = ModuleManager.Exists && ModuleManager.Instance.IsTickingPaused;
        if (!stopped) elapsed += Time.unscaledDeltaTime;

        if (clockText == null) return;

        string now = Now;
        if (now == written) return;
        written = now;
        clockText.text = now;
    }
}
