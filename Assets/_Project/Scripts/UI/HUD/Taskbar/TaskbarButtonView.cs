using TMPro;
using UnityEngine;

/// <summary>How a taskbar button looks: up, pushed in (its app in front), or lit to call for attention.</summary>
public enum TaskbarButtonState { Normal, Pressed, Flash, Alarm }

/// <summary>
/// One button of the Architect's taskbar, presentation only: the Win95 bevel up or pushed in, the
/// theme roles of its face and label, an optional value after the label ("M1 14:35") and a badge
/// ("+"). It knows nothing about which app it is; the app components drive it. Colors go through
/// <see cref="UIThemeApplier.SetRole"/>, never Graphic.color, so they survive the applier's OnEnable.
/// </summary>
[DisallowMultipleComponent]
public class TaskbarButtonView : MonoBehaviour
{
    [SerializeField] private UIBevelFrame bevel;
    [SerializeField] private UIThemeApplier background;
    [SerializeField] private UIThemeApplier label;

    [Tooltip("Optional: the value after the label (DEVICE.EXE's countdown). Empty hides it.")]
    [SerializeField] private TMP_Text valueText;
    [SerializeField] private UIThemeApplier valueRole;

    [Tooltip("Optional: the badge over the button's corner (LEDGER.EXE's +).")]
    [SerializeField] private GameObject badgeRoot;
    [SerializeField] private TMP_Text badgeText;

    private bool hasState;
    private TaskbarButtonState state;

    // A color of its own for the value (DEVICE.EXE's countdown going amber, then red), over the
    // state's text color; null = the state's.
    private UIThemeRole? valueColor;
    private TMP_Text labelText;

    public TaskbarButtonState State => state;

    private void Awake()
    {
        if (!hasState) SetState(TaskbarButtonState.Normal);
        if (badgeRoot != null && (badgeText == null || string.IsNullOrEmpty(badgeText.text))) badgeRoot.SetActive(false);
    }

    public void SetState(TaskbarButtonState newState)
    {
        if (hasState && newState == state) return;
        hasState = true;
        state = newState;

        if (bevel != null)
            bevel.Style = newState == TaskbarButtonState.Pressed ? UIBevelFrame.BevelStyle.Sunken : UIBevelFrame.BevelStyle.Raised;

        UIThemeRole face, text;
        switch (newState)
        {
            case TaskbarButtonState.Pressed:
                face = UIThemeRole.SurfacePanel; text = UIThemeRole.TextPrimary; break;
            case TaskbarButtonState.Flash:
                face = UIThemeRole.TimerWarning; text = UIThemeRole.SurfaceScreen; break;
            case TaskbarButtonState.Alarm:
                face = UIThemeRole.TimerCritical; text = UIThemeRole.TextPrimary; break;
            default:
                // Dark neutral grey with light text: it stands out from the red bar without going
                // white, and the amber and red of the module time still read on it.
                face = UIThemeRole.SurfaceButton; text = UIThemeRole.TextPrimary; break;
        }

        if (background != null) background.SetRole(face);
        if (label != null) label.SetRole(text);
        stateText = text;
        if (valueRole != null) valueRole.SetRole(valueColor ?? text);
    }

    private UIThemeRole stateText = UIThemeRole.TextPrimary;

    /// <summary>The value's own color, whatever the state (null = the state's text color): the
    /// module time turns amber and red like the camera feed's readout did, the button stays as it is.</summary>
    public void SetValueColor(UIThemeRole? role)
    {
        if (valueColor == role) return;
        valueColor = role;
        if (valueRole != null) valueRole.SetRole(role ?? stateText);
    }

    /// <summary>The button's name (FEED_03 → FEED_1_12 while a security camera is on the air).</summary>
    public void SetLabel(string text)
    {
        if (labelText == null && label != null) labelText = label.GetComponent<TMP_Text>();
        if (labelText == null) return;

        string shown = text ?? string.Empty;
        if (labelText.text != shown) labelText.text = shown;
    }

    /// <summary>The value after the label; null or empty hides it.</summary>
    public void SetValue(string value)
    {
        if (valueText == null) return;
        string shown = value ?? string.Empty;
        if (valueText.text != shown) valueText.text = shown;
    }

    /// <summary>The badge's text; null or empty hides it.</summary>
    public void SetBadge(string text)
    {
        if (badgeRoot == null) return;
        bool show = !string.IsNullOrEmpty(text);
        if (show && badgeText != null && badgeText.text != text) badgeText.text = text;
        if (badgeRoot.activeSelf != show) badgeRoot.SetActive(show);
    }
}
