using UnityEngine;

/// <summary>
/// Single source of truth for the colors of the WIRED UI ("grey 1995 application" look).
///
/// The palette was NOT invented here: it was extracted from CanvasSettings.prefab, which was
/// already built to the target mockup. Keeping it in one asset stops the next panel from
/// diverging the way the inventory did.
///
/// Usage: drop a <see cref="UIThemeApplier"/> on any Image / TextMeshProUGUI that must follow
/// the theme and pick a role. Do not hardcode colors in prefabs any more.
///
/// Note on the accent: docs/Materials-System.md reserves #CC1A1A for danger in the 3D world
/// (emergency lights, exploded modules, traps). In the UI it is the single accent color, which
/// is what CanvasSettings.prefab already does and what the inventory spec asks for in the
/// selected-item border. The 3D rule is unaffected.
/// </summary>
[CreateAssetMenu(fileName = "UITheme", menuName = "Scriptable Objects/SO_UIThemeConfig")]
public class SO_UIThemeConfig : ScriptableObject
{
    [Header("Surfaces")]
    public Color SurfaceScreen;
    public Color SurfacePanel;
    public Color SurfaceRaised;
    public Color SurfaceFooter;
    public Color SurfaceTabs;
    [Tooltip("Full-screen dim behind a modal. Carries its own alpha.")]
    public Color Dim;

    [Tooltip("Black level of a powered CRT tube: the ground of a canvas shown through " +
             "CanvasCRTPresenter. Not pure black on purpose — the tube's scanlines, vignette, roll bar " +
             "and grain are all multiplicative, so on #000000 they have nothing to act on and the " +
             "screen reads as a black rectangle instead of a switched-on set.")]
    public Color SurfaceTube;

    [Header("Borders")]
    public Color BorderHairline;
    public Color BorderStrong;
    public Color Divider;

    [Header("Bevel (Win95-style frames, see UIBevelFrame)")]
    [Tooltip("Lit edge: top and left of a raised frame, bottom and right of a sunken one.")]
    public Color BevelLight;
    [Tooltip("Shaded edge, opposite BevelLight.")]
    public Color BevelShadow;
    [Tooltip("Outermost ring of every frame. Black, so every framed element reads as cut out of the panel.")]
    public Color Outline;

    [Header("Text")]
    public Color TextPrimary;
    public Color TextSecondary;
    public Color TextMuted;
    public Color TextDisabled;

    [Header("Accent")]
    public Color Accent;
    public Color AccentHover;
    public Color AccentBgSubtle;
    public Color AccentBgDeep;
    public Color AccentBorder;

    [Header("Module timer (keep equal to PlayerCamera.mat _TimerWarningColor / _TimerCriticalColor)")]
    [Tooltip("The module time with a quarter of it left: DEVICE.EXE on the Architect's taskbar.")]
    public Color TimerWarning;
    [Tooltip("The module time with a tenth of it left, or its last seconds: DEVICE.EXE on the taskbar.")]
    public Color TimerCritical;

    [Header("Architect's taskbar")]
    [Tooltip("The face of a taskbar button that is up: a dark neutral grey, so the buttons, their " +
             "labels and icons stand out from the red bar without going white.")]
    public Color SurfaceButton;

    // -- Public API -------------------

    /// <summary>Returns the color of the requested role. Unknown roles fall back to TextPrimary.</summary>
    public Color Get(UIThemeRole role) => role switch
    {
        UIThemeRole.SurfaceScreen  => SurfaceScreen,
        UIThemeRole.SurfacePanel   => SurfacePanel,
        UIThemeRole.SurfaceRaised  => SurfaceRaised,
        UIThemeRole.SurfaceFooter  => SurfaceFooter,
        UIThemeRole.SurfaceTabs    => SurfaceTabs,
        UIThemeRole.Dim            => Dim,
        UIThemeRole.SurfaceTube    => SurfaceTube,
        UIThemeRole.BorderHairline => BorderHairline,
        UIThemeRole.BorderStrong   => BorderStrong,
        UIThemeRole.Divider        => Divider,
        UIThemeRole.TextPrimary    => TextPrimary,
        UIThemeRole.TextSecondary  => TextSecondary,
        UIThemeRole.TextMuted      => TextMuted,
        UIThemeRole.TextDisabled   => TextDisabled,
        UIThemeRole.Accent         => Accent,
        UIThemeRole.AccentHover    => AccentHover,
        UIThemeRole.AccentBgSubtle => AccentBgSubtle,
        UIThemeRole.AccentBgDeep   => AccentBgDeep,
        UIThemeRole.AccentBorder   => AccentBorder,
        UIThemeRole.BevelLight     => BevelLight,
        UIThemeRole.BevelShadow    => BevelShadow,
        UIThemeRole.Outline        => Outline,
        UIThemeRole.TimerWarning   => TimerWarning,
        UIThemeRole.TimerCritical  => TimerCritical,
        UIThemeRole.SurfaceButton  => SurfaceButton,
        _ => TextPrimary
    };

    // -- Default values (call from the Inspector's context menu) -------------------

    /// <summary>
    /// Fills every field with the WIRED base palette. Use it to get back to it after tuning.
    ///
    /// The surfaces started out as the greys of CanvasSettings.prefab and were pushed to near-black
    /// for the inventory redesign: the art notes asked for a black ground rather than grey, with
    /// tones that go with it. The blacks lean faintly red so they sit with the accent instead of
    /// reading as neutral grey. CanvasSettings itself does not use this asset, so it still has the
    /// old greys.
    /// </summary>
    [ContextMenu("Reset to WIRED design values")]
    public void ResetToDesignDefaults()
    {
        // Surfaces
        SurfaceScreen  = HexToColor("#000000"); // outermost frame, list and text wells
        SurfacePanel   = HexToColor("#0B0909"); // window panels
        SurfaceRaised  = HexToColor("#151111"); // buttons, doc box, raised rows
        SurfaceFooter  = HexToColor("#080606"); // title bars
        SurfaceTabs    = HexToColor("#0A0808"); // tab rail
        Dim            = HexToColor("#000000E0"); // behind the inventory — 88% alpha, black not grey
        SurfaceTube    = HexToColor("#0A0A0A"); // CRT ground: lifted just enough for the tube to breathe

        // Borders
        BorderHairline = HexToColor("#241C1C");
        BorderStrong   = HexToColor("#3A2E2E"); // scrollbar handles, hover on hairline
        Divider        = HexToColor("#000000");

        // Bevel
        BevelLight     = HexToColor("#6B5959"); // must read at a glance on #0B0909, or the bevel is lost
        BevelShadow    = HexToColor("#000000");
        Outline        = HexToColor("#000000");

        // Text
        TextPrimary    = HexToColor("#E0E0E0");
        TextSecondary  = HexToColor("#BBBBBB");
        TextMuted      = HexToColor("#888888");
        TextDisabled   = HexToColor("#555555");

        // Accent — the only chromatic color in the whole UI
        Accent         = HexToColor("#CC1A1A"); // selected row bar
        AccentHover    = HexToColor("#EE3333");
        AccentBgSubtle = HexToColor("#1A0808"); // selected row background
        AccentBgDeep   = HexToColor("#140606"); // BtnApply background
        AccentBorder   = HexToColor("#4B0C0C"); // BtnReset border

        TimerWarning   = HexToColor("#FF9900"); // = PlayerCamera.mat _TimerWarningColor (1, 0.6, 0)
        TimerCritical  = HexToColor("#CC1A1A"); // = PlayerCamera.mat _TimerCriticalColor
        SurfaceButton  = HexToColor("#3A3A3A"); // taskbar button face

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log("[SO_UIThemeConfig] UI design values restored.");
#endif
    }

#if UNITY_EDITOR
    /// <summary>
    /// Editor only: lets every live UIThemeApplier repaint as soon as a token changes,
    /// so the palette can be tuned without entering Play mode.
    /// </summary>
    public static event System.Action OnThemeChanged;

    /// <summary>
    /// Domain reload may be disabled: drops the listeners of a previous run. The appliers in the
    /// scenes subscribe again in their OnEnable when Play starts.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => OnThemeChanged = null;

    private void OnValidate() => OnThemeChanged?.Invoke();
#endif

    // -- Helpers -------------------

    private static Color HexToColor(string hex)
    {
        ColorUtility.TryParseHtmlString(hex, out Color color);
        return color;
    }
}

public enum UIThemeRole
{
    SurfaceScreen,
    SurfacePanel,
    SurfaceRaised,
    SurfaceFooter,
    SurfaceTabs,
    Dim,

    BorderHairline,
    BorderStrong,
    Divider,

    TextPrimary,
    TextSecondary,
    TextMuted,
    TextDisabled,

    Accent,
    AccentHover,
    AccentBgSubtle,
    AccentBgDeep,
    AccentBorder,

    // Appended, never inserted: UIThemeApplier stores the role as its index, so a value added in
    // the middle would silently repaint every node that already picked a role after it.
    BevelLight,
    BevelShadow,
    Outline,
    SurfaceTube,
    TimerWarning,
    TimerCritical,
    SurfaceButton
}
