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
/// A thing of the menu room that works as a menu button. Pointing at it shows its name and lights
/// it; clicking raises <see cref="Pressed"/>, and the menu does the rest. It answers only while the
/// camera rests at the starting view. Needs a collider on it or below it, and a PhysicsRaycaster
/// on the camera.
/// </summary>
[DisallowMultipleComponent]
public class MenuRoomButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    private const float UnavailableAlpha = 0.3f;
    private const float GlowPerSecond = 6f;

    public static event Action<EMenuOption> Pressed;

    private static readonly HashSet<EMenuOption> Unavailable = new HashSet<EMenuOption>();

    [SerializeField] private EMenuOption option;

    [Tooltip("Optional. Name shown while pointed at.")]
    [SerializeField] private TMP_Text label;

    [Tooltip("Optional. Light raised while pointed at, from whatever it has at rest.")]
    [SerializeField] private Light glow;

    [SerializeField, Min(0f)] private float glowIntensity = 0.6f;

    private float restIntensity;
    private bool pointed;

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

    private bool Available => !Unavailable.Contains(option);

    private void Awake()
    {
        if (glow != null) restIntensity = glow.intensity;
        if (label != null) label.gameObject.SetActive(false);
    }

    private void OnDisable() => pointed = false;

    private void Update()
    {
        bool shown = pointed && AtStartingView;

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
