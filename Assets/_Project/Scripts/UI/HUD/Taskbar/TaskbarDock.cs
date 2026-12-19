using UnityEngine;

/// <summary>
/// Where the Architect's taskbar has its DEVICE.EXE button on screen, for the camera feed: a module
/// starting sweeps its readout through the middle of the picture and sends it into that button,
/// which takes the countdown from there (<see cref="PlayerCameraFeed.OnReadoutDocked"/>). Written by
/// <see cref="DeviceTaskButton"/> while it is enabled; no button = the readout goes to its corner,
/// as it did before the taskbar.
/// </summary>
public static class TaskbarDock
{
    /// <summary>True while a DEVICE.EXE button is on screen.</summary>
    public static bool HasDevice { get; private set; }

    /// <summary>The button's centre in viewport coordinates (0..1, bottom left = 0,0).</summary>
    public static Vector2 DevicePoint { get; private set; }

    /// <summary>Where LEDGER.EXE's window grows out of and shrinks back into: the LEDGER.EXE button,
    /// while it is enabled (<see cref="LedgerWindowOrigin"/>).</summary>
    public static RectTransform LedgerOrigin { get; private set; }

    public static void SetLedgerOrigin(RectTransform origin) => LedgerOrigin = origin;

    public static void ClearLedgerOrigin(RectTransform origin)
    {
        if (LedgerOrigin == origin) LedgerOrigin = null;
    }

    public static void SetDevice(Vector2 viewport)
    {
        DevicePoint = viewport;
        HasDevice = true;
    }

    public static void ClearDevice()
    {
        HasDevice = false;
        DevicePoint = Vector2.zero;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        ClearDevice();
        LedgerOrigin = null;
    }
}
