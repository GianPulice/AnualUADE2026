using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Holds the ambient light and the reflections of the menu room, so that only its own lamps light
/// it. The scene's Lighting window is not enough: in game the settings that apply are those of
/// the active scene, which is not the menu's. While this is enabled in Play it holds its values
/// every frame — booting swaps the active scene, and a scene that finishes loading can bring the
/// stored settings back — and puts the originals back on disable.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class MenuRoomAmbient : MonoBehaviour
{
    [Tooltip("Light that reaches everything, lamps or not. Black = only the lamps show anything.")]
    [SerializeField] private Color ambient = Color.black;

    [Tooltip("Reflections of the sky on shiny surfaces. 0 = none.")]
    [SerializeField, Range(0f, 1f)] private float reflections;

    // The scene whose settings were saved, and what it had.
    private Scene darkened;
    private AmbientMode previousMode;
    private Color previousAmbient;
    private float previousReflections;

    private void OnEnable() => Apply();

    private void OnValidate()
    {
        if (isActiveAndEnabled) Apply();
    }

    private void LateUpdate()
    {
        if (Application.isPlaying) Apply();
    }

    private void OnDisable()
    {
        if (!Application.isPlaying || !darkened.IsValid()) return;

        if (SceneManager.GetActiveScene() == darkened)
        {
            RenderSettings.ambientMode = previousMode;
            RenderSettings.ambientLight = previousAmbient;
            RenderSettings.reflectionIntensity = previousReflections;
        }

        darkened = default;
    }

    private void Apply()
    {
        Scene active = SceneManager.GetActiveScene();

        // Out of Play, only ever write the settings of this object's own scene.
        if (!Application.isPlaying)
        {
            if (gameObject.scene != active) return;
        }
        else if (darkened != active)
        {
            darkened = active;
            previousMode = RenderSettings.ambientMode;
            previousAmbient = RenderSettings.ambientLight;
            previousReflections = RenderSettings.reflectionIntensity;
        }

        // Only on a difference, so holding it costs three reads a frame.
        if (RenderSettings.ambientMode != AmbientMode.Flat) RenderSettings.ambientMode = AmbientMode.Flat;
        if (RenderSettings.ambientLight != ambient) RenderSettings.ambientLight = ambient;
        if (!Mathf.Approximately(RenderSettings.reflectionIntensity, reflections))
            RenderSettings.reflectionIntensity = reflections;
    }
}
