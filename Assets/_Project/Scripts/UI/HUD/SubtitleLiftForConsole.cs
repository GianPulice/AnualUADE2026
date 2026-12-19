using UnityEngine;

/// <summary>
/// Lifts the Architect's subtitles above his console window while it is open: his voice and his
/// written comments may come at the same time, and both sit at the bottom of the screen. Goes on
/// the subtitle's RectTransform (anchored at the bottom); eases back down when the window closes.
/// Unscaled, so it moves under any time scale.
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class SubtitleLiftForConsole : MonoBehaviour
{
    [Tooltip("Canvas units between the top of the console window and the subtitle's bottom.")]
    [SerializeField, Min(0f)] private float clearance = 16f;

    [SerializeField, Min(0.01f)] private float seconds = 0.2f;

    private RectTransform rect;
    private float restY;
    private float currentY;

    private void Awake()
    {
        rect = (RectTransform)transform;
        restY = currentY = rect.anchoredPosition.y;
    }

    private void OnDisable()
    {
        currentY = restY;
        if (rect != null) rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, restY);
    }

    private void Update()
    {
        float target = ConsolePopupView.IsOpen ? Mathf.Max(restY, ConsolePopupView.VisibleTop + clearance) : restY;
        if (Mathf.Approximately(currentY, target)) return;

        // Constant speed: a window's height (~150 u) in `seconds`, up or down.
        currentY = Mathf.MoveTowards(currentY, target, 150f / seconds * Time.unscaledDeltaTime);
        rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, currentY);
    }
}
