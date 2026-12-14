using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The name of a menu option written over the thing that is the option in the menu room — mostly a
/// monitor: the option in large letters on a dark band along the bottom of the screen, and the
/// camera's name with a red dot in a corner, like the overlay of a security feed.
///
/// It is UI drawn over the room, not text in the world: the PS1 pass brings the room down to a few
/// hundred lines and no text in the world survives it legibly. Every frame it is laid over where the
/// screen falls on the display, so it stays on the monitor while the head turns. Its layout is
/// authored <see cref="referenceWidth"/> pixels across and scaled to the width the screen takes on
/// the display. Showing and hiding it with the view is <see cref="MenuRoomOverlay"/>'s.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
// After the CinemachineBrain (default order), which places the camera in its LateUpdate.
[DefaultExecutionOrder(100)]
public class MenuMonitorCaption : MonoBehaviour
{
    [Tooltip("The option this names. Its transform is where the screen is.")]
    [SerializeField] private MenuRoomButton button;

    [Tooltip("Size of the area the caption covers, in the button's units (metres at scale 1), centred " +
             "on it and in its XY plane: the glass of the monitor.")]
    [SerializeField] private Vector2 screenSize = new Vector2(0.405f, 0.345f);

    [Tooltip("Where that area is from the button, in its own axes.")]
    [SerializeField] private Vector3 screenOffset;

    [Tooltip("Width, in canvas pixels, the layout below is authored at. The caption is scaled from it " +
             "to the width the screen takes on the display.")]
    [SerializeField, Min(1f)] private float referenceWidth = 280f;

    [Header("Parts")]
    [Tooltip("The option, in large letters.")]
    [SerializeField] private TMP_Text title;

    [Tooltip("Optional. Dark band behind the title.")]
    [SerializeField] private Graphic band;

    [Tooltip("Optional. Name of the camera, small, in a corner.")]
    [SerializeField] private TMP_Text cameraTag;

    [Tooltip("Optional. Red dot of a live feed: blinking while the option can be used, off while it cannot.")]
    [SerializeField] private Graphic recDot;

    [Header("Text")]
    [SerializeField] private string optionName = "NEW GAME";
    [SerializeField] private string cameraName = "CAM 01";

    [Tooltip("Added to the camera's name while the option cannot be used (Load Game with no saves).")]
    [SerializeField] private string unavailableNote = "NO SIGNAL";

    [Header("Look")]
    [SerializeField] private Color titleColor = new Color(0.89f, 0.92f, 0.93f, 1f);
    [SerializeField] private Color titleHighlighted = Color.white;
    [SerializeField, Range(0f, 1f)] private float bandAlpha = 0.72f;
    [SerializeField, Range(0f, 1f)] private float bandAlphaHighlighted = 0.9f;

    [Tooltip("Alpha of the title while the option cannot be used.")]
    [SerializeField, Range(0f, 1f)] private float unavailableAlpha = 0.4f;

    [Tooltip("Blinks of the red dot per second.")]
    [SerializeField, Min(0.1f)] private float recBlinkHz = 1f;

    private RectTransform rect;
    private RectTransform area;
    private Canvas canvas;
    private Camera view;

    private void Awake()
    {
        rect = (RectTransform)transform;
        area = rect.parent as RectTransform;
        canvas = GetComponentInParent<Canvas>();

        // Placed from the centre of the canvas: see Place.
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
    }

    private void LateUpdate()
    {
        if (button == null || area == null) return;

        if (view == null || !view.isActiveAndEnabled) view = Camera.main;
        bool placed = view != null && Place();
        // Behind the camera or off any camera: nothing to write on.
        rect.localScale = placed ? rect.localScale : Vector3.zero;

        Style();
    }

    /// <summary>Lays the caption over the screen as the display shows it; false when it is not in view.</summary>
    private bool Place()
    {
        Transform anchor = button.transform;
        Vector2 half = screenSize * 0.5f;
        Camera uiCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;

        Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 max = new Vector2(float.MinValue, float.MinValue);
        for (int corner = 0; corner < 4; corner++)
        {
            float x = (corner & 1) == 0 ? -half.x : half.x;
            float y = (corner & 2) == 0 ? -half.y : half.y;
            Vector3 onScreen = view.WorldToScreenPoint(anchor.TransformPoint(screenOffset + new Vector3(x, y, 0f)));
            if (onScreen.z <= 0f) return false;

            RectTransformUtility.ScreenPointToLocalPointInRectangle(area, onScreen, uiCamera, out Vector2 local);
            min = Vector2.Min(min, local);
            max = Vector2.Max(max, local);
        }

        Vector2 size = max - min;
        if (size.x < 1f || size.y < 1f) return false;

        float scale = size.x / referenceWidth;
        // Relative to the pivot of the area, which ScreenPointToLocalPointInRectangle measures from.
        Vector2 pivotOffset = (area.pivot - new Vector2(0.5f, 0.5f)) * area.rect.size;
        rect.anchoredPosition = (min + max) * 0.5f + pivotOffset;
        rect.sizeDelta = new Vector2(referenceWidth, size.y / scale);
        rect.localScale = new Vector3(scale, scale, 1f);
        return true;
    }

    private void Style()
    {
        bool available = button.Available;
        bool highlighted = available && button.Highlighted;

        if (title != null)
        {
            // A monospaced font: the cursor and the space are as wide, so the name does not move.
            string text = (highlighted ? "> " : "  ") + optionName;
            if (title.text != text) title.text = text;

            Color color = highlighted ? titleHighlighted : titleColor;
            color.a *= available ? 1f : unavailableAlpha;
            title.color = color;
        }

        if (band != null)
        {
            Color color = band.color;
            color.a = highlighted ? bandAlphaHighlighted : bandAlpha;
            band.color = color;
        }

        if (cameraTag != null)
        {
            string text = available || string.IsNullOrEmpty(unavailableNote)
                ? cameraName
                : cameraName + "  " + unavailableNote;
            if (cameraTag.text != text) cameraTag.text = text;
        }

        if (recDot != null)
            recDot.enabled = available && Mathf.Repeat(Time.unscaledTime * recBlinkHz, 1f) < 0.5f;
    }
}
