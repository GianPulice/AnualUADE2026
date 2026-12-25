using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Applies resolution, window mode, FPS limit and VSync from PlayerPrefs to the engine.
///   - Resolution: saved as width/height (<see cref="WidthKey"/> / <see cref="HeightKey"/>) and
///                 picked from <see cref="AvailableResolutions"/>, the display's own sizes. First
///                 run, or a saved size this display does not offer, uses the native size.
///   - Mode:       FullScreenWindow ("Fullscreen"), Windowed, FullScreenWindow ("Borderless")
///   - FPS:        -1 (no limit), 30, 60, 120, 144
///
/// IMPORTANT: Screen.SetResolution is a no-op in the Editor's Play Mode; test in a standalone build.
/// VSync > 0 ignores targetFrameRate.
///
/// Place this component on a persistent GameObject (e.g. the AudioManager's, or a bootstrap one).
/// </summary>
public class ScreenSettingsApplier : MonoBehaviour
{
    /// <summary>PlayerPrefs keys for the saved resolution, written by <see cref="SettingsModel"/>.</summary>
    public const string WidthKey  = "Settings_ResolutionWidth";
    public const string HeightKey = "Settings_ResolutionHeight";

    // Older builds saved an index into a fixed list. Read once to migrate, then deleted.
    private const string KEY_LEGACY_RESOLUTION_INDEX = "Settings_ResolutionIndex";
    private const string KEY_WINDOW_MODE = "Settings_WindowMode";
    private const string KEY_FPS_LIMIT   = "Settings_FPSLimit";
    private const string KEY_VSYNC       = "Settings_VSync";

    // The fixed list the legacy index pointed into, in its old order. Migration only.
    private static readonly Vector2Int[] LegacyResolutions =
    {
        new Vector2Int(1920, 1080),
        new Vector2Int(2560, 1440),
        new Vector2Int(3840, 2160),
        new Vector2Int(1366, 768),
        new Vector2Int(1280, 720),
    };

    // "Fullscreen" is borderless too, never ExclusiveFullScreen. Exclusive on DX12 crashes the
    // player on some machines when it loses focus without minimizing (Win key, Win+Shift+S):
    // Unity bug UUM-134743, present in our 6000.4.1f1 and only "reduced" in 6000.4.3f1, whose
    // release note recommends FullScreenWindow. It is also the default, so it hit every first run.
    // Index 0 and 2 being the same mode is on purpose: the dropdown keeps both labels.
    private static readonly FullScreenMode[] Modes =
    {
        FullScreenMode.FullScreenWindow,
        FullScreenMode.Windowed,
        FullScreenMode.FullScreenWindow,
    };

    private static readonly int[] FpsTargets = { -1, 30, 60, 120, 144 };

    private static List<Vector2Int> resolutions;
    private static int nativeIndex;

    // Domain reload may be off: drop the cached list so a new Play reads the display again.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        resolutions = null;
        nativeIndex = 0;
    }

    /// <summary>
    /// The sizes the settings dropdown offers, largest first: every distinct width x height the
    /// display reports, none bigger than the display, the native size always included. Built
    /// once per session, so dropdown indices and the model's index stay in step.
    /// </summary>
    public static IReadOnlyList<Vector2Int> AvailableResolutions
    {
        get { EnsureResolutions(); return resolutions; }
    }

    /// <summary>Index of the display's native size in <see cref="AvailableResolutions"/>.</summary>
    public static int NativeResolutionIndex
    {
        get { EnsureResolutions(); return nativeIndex; }
    }

    /// <summary>Dropdown label for a size, in the format the old fixed options used.</summary>
    public static string FormatResolution(Vector2Int size) => $"{size.x} x {size.y}";

    /// <summary>
    /// Index in <see cref="AvailableResolutions"/> of the saved size. Native when nothing is
    /// saved or the saved size is not offered here. Migrates the old index key on first read.
    /// </summary>
    public static int GetSavedResolutionIndex()
    {
        EnsureResolutions();
        MigrateLegacyIndex();

        if (!PlayerPrefs.HasKey(WidthKey) || !PlayerPrefs.HasKey(HeightKey)) return nativeIndex;
        int found = resolutions.IndexOf(new Vector2Int(PlayerPrefs.GetInt(WidthKey), PlayerPrefs.GetInt(HeightKey)));
        return found >= 0 ? found : nativeIndex;
    }

    /// <summary>Writes the size at <paramref name="index"/> (clamped). Caller saves PlayerPrefs.</summary>
    public static void SetSavedResolutionIndex(int index)
    {
        EnsureResolutions();
        Vector2Int size = resolutions[Mathf.Clamp(index, 0, resolutions.Count - 1)];
        PlayerPrefs.SetInt(WidthKey,  size.x);
        PlayerPrefs.SetInt(HeightKey, size.y);
    }

    private void Awake()
    {
        SettingsModel.OnSettingsApplied += Apply;
        Apply();
    }

    private void OnDestroy() => SettingsModel.OnSettingsApplied -= Apply;

    private void Apply()
    {
        int m = Mathf.Clamp(PlayerPrefs.GetInt(KEY_WINDOW_MODE, 0), 0, Modes.Length - 1);
        int f = Mathf.Clamp(PlayerPrefs.GetInt(KEY_FPS_LIMIT,   0), 0, FpsTargets.Length - 1);
        bool vsync = PlayerPrefs.GetInt(KEY_VSYNC, 1) != 0;

        Vector2Int size = AvailableResolutions[GetSavedResolutionIndex()];
        var mode = Modes[m];

        // Anti-flicker guard: only change resolution/mode if it differs from the current state.
        if (Screen.width != size.x || Screen.height != size.y || Screen.fullScreenMode != mode)
            Screen.SetResolution(size.x, size.y, mode);

        QualitySettings.vSyncCount = vsync ? 1 : 0;
        Application.targetFrameRate = FpsTargets[f];
    }

    private static void EnsureResolutions()
    {
        if (resolutions != null) return;

        Vector2Int native = GetNativeSize();
        resolutions = new List<Vector2Int>();
        foreach (Resolution r in Screen.resolutions)
        {
            var size = new Vector2Int(r.width, r.height);
            // Screen.resolutions lists each size once per refresh rate: keep one.
            if (size.x <= 0 || size.y <= 0 || size.x > native.x || size.y > native.y) continue;
            if (!resolutions.Contains(size)) resolutions.Add(size);
        }
        if (!resolutions.Contains(native)) resolutions.Add(native);

        // Largest first: by width, then height.
        resolutions.Sort((a, b) => a.x != b.x ? b.x.CompareTo(a.x) : b.y.CompareTo(a.y));
        nativeIndex = resolutions.IndexOf(native);
    }

    // The monitor's native size. Display.systemWidth/Height do not change with the window mode;
    // Screen.currentResolution (the desktop's mode) is the fallback where they report nothing.
    private static Vector2Int GetNativeSize()
    {
        Display display = Display.main;
        if (display != null && display.systemWidth > 0 && display.systemHeight > 0)
            return new Vector2Int(display.systemWidth, display.systemHeight);
        Resolution current = Screen.currentResolution;
        return new Vector2Int(Mathf.Max(1, current.width), Mathf.Max(1, current.height));
    }

    // An old save holds only the index. Map it to the size it meant, if this display offers it,
    // else leave the new keys unset so the native size is used. Either way the old key goes.
    private static void MigrateLegacyIndex()
    {
        if (!PlayerPrefs.HasKey(KEY_LEGACY_RESOLUTION_INDEX)) return;

        int legacy = PlayerPrefs.GetInt(KEY_LEGACY_RESOLUTION_INDEX);
        PlayerPrefs.DeleteKey(KEY_LEGACY_RESOLUTION_INDEX);
        if (!PlayerPrefs.HasKey(WidthKey) && legacy >= 0 && legacy < LegacyResolutions.Length
            && resolutions.Contains(LegacyResolutions[legacy]))
        {
            PlayerPrefs.SetInt(WidthKey,  LegacyResolutions[legacy].x);
            PlayerPrefs.SetInt(HeightKey, LegacyResolutions[legacy].y);
        }
        PlayerPrefs.Save();
    }
}
