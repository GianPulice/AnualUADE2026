using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Draws the main menu on the room's console monitor while there is one
/// (<see cref="MenuConsoleScreen"/>): the canvas goes into the world over that screen, with only the
/// buttons, bigger and tighter. Without a console the menu stays over the screen as laid out in
/// the prefab.
/// </summary>
[DisallowMultipleComponent]
public class MainMenuConsole : MonoBehaviour
{
    [SerializeField] private Canvas canvas;
    [SerializeField] private MainMenuView view;
    [SerializeField] private RectTransform title;
    [SerializeField] private VerticalLayoutGroup buttons;

    [Header("On the console")]
    [Tooltip("Width of the canvas in its own pixels; the height follows the screen's shape.")]
    [SerializeField, Min(100f)] private float pixelWidth = 400f;

    [SerializeField, Min(0.1f)] private float buttonsScale = 1.2f;
    [SerializeField, Min(0f)] private float buttonsSpacing = 10f;

    private struct Layout
    {
        public Vector2 anchorMin, anchorMax, pivot, position;
        public Vector3 scale;
        public float spacing;
    }

    private MenuConsoleScreen placedOn;
    private Layout original;
    private RenderMode originalMode;

    private void LateUpdate()
    {
        // The room is another scene: it can arrive after the menu.
        MenuConsoleScreen console = MenuConsoleScreen.Current;
        // By reference: a destroyed console compares equal to null, and the menu is still on it.
        if (ReferenceEquals(console, placedOn)) return;

        Restore();
        if (console != null) Place(console);
    }

    private void Place(MenuConsoleScreen console)
    {
        if (canvas == null || buttons == null) return;

        var group = (RectTransform)buttons.transform;
        original = new Layout
        {
            anchorMin = group.anchorMin,
            anchorMax = group.anchorMax,
            pivot = group.pivot,
            position = group.anchoredPosition,
            scale = group.localScale,
            spacing = buttons.spacing
        };
        originalMode = canvas.renderMode;

        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;

        var root = (RectTransform)canvas.transform;
        root.pivot = new Vector2(0.5f, 0.5f);
        root.sizeDelta = new Vector2(pixelWidth, pixelWidth * console.Size.y / console.Size.x);
        root.localScale = Vector3.one * (console.Size.x / pixelWidth);
        root.SetPositionAndRotation(console.transform.position, console.transform.rotation);

        group.anchorMin = group.anchorMax = group.pivot = new Vector2(0.5f, 0.5f);
        group.anchoredPosition = Vector2.zero;
        group.localScale = Vector3.one * buttonsScale;
        buttons.spacing = buttonsSpacing;

        if (title != null) title.gameObject.SetActive(false);
        if (view != null) view.StaysVisible = true;
        placedOn = console;
    }

    private void Restore()
    {
        if (ReferenceEquals(placedOn, null)) return;

        var group = (RectTransform)buttons.transform;
        group.anchorMin = original.anchorMin;
        group.anchorMax = original.anchorMax;
        group.pivot = original.pivot;
        group.anchoredPosition = original.position;
        group.localScale = original.scale;
        buttons.spacing = original.spacing;
        canvas.renderMode = originalMode;

        if (title != null) title.gameObject.SetActive(true);
        if (view != null) view.StaysVisible = false;
        placedOn = null;
    }
}
