using System;
using UnityEngine;

/// <summary>
/// The monitor the main menu is drawn on: this object's pose and size are the surface the menu
/// canvas takes (<c>MainMenuConsole</c>), forward pointing into the screen. Turn the object off to
/// go back to the menu over the screen; the monitors it took return to the camera rotation.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class MenuConsoleScreen : MonoBehaviour
{
    public static MenuConsoleScreen Current { get; private set; }

    [Tooltip("Metres of screen the menu may cover.")]
    [SerializeField] private Vector2 size = new Vector2(0.38f, 0.32f);

    [Tooltip("Monitors that stop showing places: kept dark under the menu and the title.")]
    [SerializeField] private MenuMonitorScreen[] monitors = new MenuMonitorScreen[0];

    public Vector2 Size => size;

    public bool Takes(MenuMonitorScreen monitor) => Array.IndexOf(monitors, monitor) >= 0;

    private void OnEnable()
    {
        Current = this;

        foreach (MenuMonitorScreen monitor in monitors)
            if (monitor != null) monitor.Show(Texture2D.blackTexture);
    }

    private void OnDisable()
    {
        if (Current == this) Current = null;
    }

    private void OnDrawGizmos()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(size.x, size.y, 0f));
    }
}
