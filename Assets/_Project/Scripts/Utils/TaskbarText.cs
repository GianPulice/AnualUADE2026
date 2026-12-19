using System.Globalization;
using UnityEngine;

/// <summary>What DEVICE.EXE shows for the module it follows.</summary>
public enum DeviceReadoutState { None, Running, Disarmed, Failed }

/// <summary>
/// The Architect's taskbar texts, pure so they can be tested: DEVICE.EXE's value and the tray's
/// diegetic clock (a start time of day plus the seconds since the level loaded, "HH:MM").
/// </summary>
public static class TaskbarText
{
    private const float SecondsPerDay = 24f * 3600f;

    /// <summary>
    /// DEVICE.EXE's value: "--:--" with no module yet, "M1 14:35" while one runs, "M1 DISARMED" /
    /// "M1 FAILED" once it ended (the words come from the feed's config).
    /// </summary>
    public static string DeviceValue(string moduleTag, DeviceReadoutState state, float secondsLeft,
                                     string disarmedWord, string failedWord)
    {
        switch (state)
        {
            case DeviceReadoutState.Running:
                int whole = Mathf.Max(0, Mathf.FloorToInt(secondsLeft));
                return $"{moduleTag} {whole / 60:00}:{whole % 60:00}";
            case DeviceReadoutState.Disarmed: return $"{moduleTag} {disarmedWord}";
            case DeviceReadoutState.Failed: return $"{moduleTag} {failedWord}";
            default: return "--:--";
        }
    }

    /// <summary>The clock <paramref name="elapsedSeconds"/> after <paramref name="startSecondsOfDay"/>,
    /// as "HH:MM", wrapping at midnight.</summary>
    public static string Clock(float startSecondsOfDay, float elapsedSeconds)
    {
        float t = Mathf.Repeat(startSecondsOfDay + Mathf.Max(0f, elapsedSeconds), SecondsPerDay);
        int minutes = Mathf.FloorToInt(t / 60f);
        return $"{minutes / 60:00}:{minutes % 60:00}";
    }

    /// <summary>Seconds of the day in "HH:MM" or "HH:MM:SS"; 0 when it does not parse.</summary>
    public static float ParseClock(string hhmmss)
    {
        if (string.IsNullOrWhiteSpace(hhmmss)) return 0f;

        string[] parts = hhmmss.Trim().Split(':');
        if (parts.Length < 2 || parts.Length > 3) return 0f;

        float total = 0f;
        float[] scale = { 3600f, 60f, 1f };
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out int value)) return 0f;
            total += value * scale[i];
        }
        return total;
    }
}
