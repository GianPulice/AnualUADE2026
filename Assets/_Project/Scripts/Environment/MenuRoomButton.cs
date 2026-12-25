using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>What a button of the main menu does. Append only: scenes store the number.</summary>
public enum EMenuOption
{
    NewGame,
    LoadGame,
    Settings,
    Exit
}

/// <summary>
/// A thing of the menu room that works as a menu button. Pointing at it lights it — and, on a
/// monitor, clears the picture up and zooms in a little; clicking raises <see cref="Pressed"/>, and
/// the menu does the rest. It answers only while the camera rests at the starting view. Needs a
/// collider on it or below it, and a PhysicsRaycaster on the camera.
///
/// Its name is written by a <see cref="MenuMonitorCaption"/>, always on screen; <see cref="label"/>
/// is the old name in the world, shown only while pointed at (the exit door keeps it).
/// </summary>
[DisallowMultipleComponent]
public class MenuRoomButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    private const float UnavailableAlpha = 0.3f;
    private const float GlowPerSecond = 6f;
    private const float FocusSeconds = 0.2f;

    public static event Action<EMenuOption> Pressed;

    private static readonly HashSet<EMenuOption> Unavailable = new HashSet<EMenuOption>();

    /// <summary>
    /// Static state survives leaving Play mode when domain reload is disabled: the previous run's
    /// listeners and which options it left unavailable. MainMenuController sets them again.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Pressed = null;
        Unavailable.Clear();
    }

    [SerializeField] private EMenuOption option;

    [Tooltip("Optional. Name shown while pointed at.")]
    [SerializeField] private TMP_Text label;

    [Tooltip("Optional. Light raised while pointed at, from whatever it has at rest.")]
    [SerializeField] private Light glow;

    [SerializeField, Min(0f)] private float glowIntensity = 0.6f;

    [Tooltip("Optional. The monitor this button is: pointed at, its picture clears up, brightens and " +
             "zooms in. Not while the option is unavailable.")]
    [SerializeField] private MenuMonitorScreen screen;

    private float restIntensity;
    private bool pointed;
    private float focus;

    /// <summary>An unavailable option still shows its name, dimmed, and does nothing.</summary>
    public static void SetAvailable(EMenuOption option, bool available)
    {
        if (available) Unavailable.Remove(option);
        else Unavailable.Add(option);
    }

    private static bool AtStartingView
    {
        get
        {
            MenuCameraDirector director = MenuCameraDirector.Current;
            return director != null && !director.IsMoving && director.View == EMenuView.Home;
        }
    }

    public EMenuOption Option => option;

    /// <summary>False while the option does nothing (Load Game with no saves).</summary>
    public bool Available => !Unavailable.Contains(option);

    /// <summary>Pointed at while the menu takes clicks: the moment it reacts.</summary>
    public bool Highlighted => pointed && AtStartingView;

    private void Awake()
    {
        if (glow != null) restIntensity = glow.intensity;
        if (label != null) label.gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        pointed = false;
        focus = 0f;
        if (screen != null) screen.SetFocus(0f);
    }

    private void Update()
    {
        bool shown = Highlighted;

        if (screen != null)
        {
            float target = shown && Available ? 1f : 0f;
            if (!Mathf.Approximately(focus, target))
            {
                focus = Mathf.MoveTowards(focus, target, Time.unscaledDeltaTime / FocusSeconds);
                // Eased: the zoom settles instead of stopping dead.
                screen.SetFocus(Mathf.SmoothStep(0f, 1f, focus));
            }
        }

        if (label != null)
        {
            if (label.gameObject.activeSelf != shown) label.gameObject.SetActive(shown);
            label.alpha = Available ? 1f : UnavailableAlpha;
        }

        if (glow != null)
        {
            float target = shown && Available ? glowIntensity : restIntensity;
            // Unscaled: Settings pauses the game.
            float step = Mathf.Max(glowIntensity, restIntensity) * GlowPerSecond * Time.unscaledDeltaTime;
            glow.intensity = Mathf.MoveTowards(glow.intensity, target, step);
        }
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        pointed = true;
        if (AtStartingView && Available) UISounds.Play(UISounds.Hover);
    }

    public void OnPointerExit(PointerEventData eventData) => pointed = false;

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left || !AtStartingView || !Available) return;

        UISounds.Play(UISounds.Click);
        Pressed?.Invoke(option);
    }
}
