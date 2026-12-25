using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Settings > Screen > Graphics (Low / Medium / High). One job: turn the saved level into the
/// detail the game renders with.
///
///   Low     textures at a quarter of their resolution, LODs drop early, no anisotropic filtering,
///           3D rendered at 75 % of the screen (URP render scale; the PS1 pixelation is coarser
///           than that anyway, and UI and render-texture cameras are not scaled), and the cheap
///           vision fog (<see cref="VisionRangeController.LowQualityFog"/>: no fog blur, fewer
///           light volumes).
///   Medium  textures at half resolution, default LOD distance, anisotropic where a texture asks.
///   High    full-resolution textures, LODs kept longer, anisotropic everywhere.
///
/// The fog's ray-march step count is a shader constant (VISION_FOG_VOLUME_STEPS), so it is not
/// touched here.
///
/// Textures only shrink if they have mipmaps: a texture imported without them (pixel-art UI, the
/// UV warning sign) always shows at full size, which is what those want.
///
/// Static and self-starting, like <see cref="GameInput"/>'s modes: applied once after the first
/// scene loads and again whenever <see cref="SettingsModel.OnSettingsApplied"/> fires, so no
/// scene needs a component placed. In the editor the original QualitySettings values and the
/// pipeline asset's render scale are put back when Play ends: changed in Play mode they would
/// otherwise stay changed in the project.
/// </summary>
public static class GraphicsQualityApplier
{
    /// <summary>PlayerPrefs key, written by <see cref="SettingsModel"/>. 0 Low, 1 Medium, 2 High.</summary>
    public const string QualityKey = "Settings_GraphicsQuality";
    private const int DefaultQuality = 2;

    private static readonly int[] TextureMipLimit = { 2, 1, 0 };
    private static readonly float[] LodBias = { 0.6f, 1f, 2f };
    private static readonly AnisotropicFiltering[] Anisotropic =
        { AnisotropicFiltering.Disable, AnisotropicFiltering.Enable, AnisotropicFiltering.ForceEnable };
    private static readonly float[] RenderScales = { 0.75f, 1f, 1f };
    private const int LowQuality = 0;

    private static bool captured;
    private static int originalMipLimit;
    private static float originalLodBias;
    private static AnisotropicFiltering originalAniso;

    // The pipeline asset whose render scale was changed, and the value it had. Only this one is
    // put back: another quality level may use a different asset.
    private static UniversalRenderPipelineAsset scaledAsset;
    private static float originalRenderScale;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        // Domain reload may be off: unsubscribe first so a second Play does not apply twice.
        SettingsModel.OnSettingsApplied -= Apply;
        SettingsModel.OnSettingsApplied += Apply;
        Application.quitting -= Restore;
        Application.quitting += Restore;
        Apply();
    }

    /// <summary>Applies the saved level.</summary>
    public static void Apply()
    {
        int q = Mathf.Clamp(PlayerPrefs.GetInt(QualityKey, DefaultQuality), 0, 2);
        if (!captured)
        {
            originalMipLimit = QualitySettings.globalTextureMipmapLimit;
            originalLodBias = QualitySettings.lodBias;
            originalAniso = QualitySettings.anisotropicFiltering;
            captured = true;
        }
        QualitySettings.globalTextureMipmapLimit = TextureMipLimit[q];
        QualitySettings.lodBias = LodBias[q];
        QualitySettings.anisotropicFiltering = Anisotropic[q];
        ApplyRenderScale(RenderScales[q]);
        VisionRangeController.LowQualityFog = q == LowQuality;
    }

    // The active asset is shared by every scene, so this is a runtime write to it: in a build it
    // lives in memory only; in the editor Restore undoes it so the .asset never keeps it.
    private static void ApplyRenderScale(float scale)
    {
        if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset asset)) return;
        if (asset != scaledAsset)
        {
            RestoreRenderScale();
            scaledAsset = asset;
            originalRenderScale = asset.renderScale;
        }
        asset.renderScale = scale;
    }

    private static void RestoreRenderScale()
    {
        if (scaledAsset != null) scaledAsset.renderScale = originalRenderScale;
        scaledAsset = null;
    }

    // Application.quitting also fires when the editor leaves Play mode.
    private static void Restore()
    {
        if (!captured || !Application.isEditor) return;
        QualitySettings.globalTextureMipmapLimit = originalMipLimit;
        QualitySettings.lodBias = originalLodBias;
        QualitySettings.anisotropicFiltering = originalAniso;
        RestoreRenderScale();
        VisionRangeController.LowQualityFog = false;
        captured = false;
    }
}
