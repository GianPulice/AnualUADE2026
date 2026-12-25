using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Screen panel. Resolution / Mode / FPSLimit / VSync are stored in the model and applied by
/// ScreenSettingsApplier on Apply (<c>Screen.SetResolution</c> +
/// <c>Application.targetFrameRate</c> + <c>QualitySettings.vSyncCount</c>).
/// Note: <c>Screen.SetResolution</c> is a no-op in the Editor's Play Mode; test in a build.
///
/// The dropdowns are populated in <see cref="Awake"/>. Resolution lists the display's own sizes
/// from <see cref="ScreenSettingsApplier.AvailableResolutions"/>, the same list the model's index
/// and the applier use; the rest use the serialized options (defaults from the
/// <c>options_menu_v2_wired.html</c> wireframe).
/// </summary>
public class SettingsPanelScreenView : MonoBehaviour
{
    [Header("Dropdowns")]
    [SerializeField] private TMP_Dropdown _dropdownResolution;
    [SerializeField] private TMP_Dropdown _dropdownWindowMode;
    [SerializeField] private TMP_Dropdown _dropdownFPSLimit;
    [Tooltip("Graphics quality: Low / Medium / High (GraphicsQualityApplier).")]
    [SerializeField] private TMP_Dropdown _dropdownGraphics;

    [Header("Toggle")]
    [SerializeField] private Toggle _toggleVSync;

    [Header("Dropdown options")]
    [Tooltip("Window modes. The index maps to the FullScreenMode enum when connected. " +
             "Current order: Fullscreen = FullScreenWindow, Windowed = Windowed, " +
             "Borderless = FullScreenWindow. Nothing uses ExclusiveFullScreen: see " +
             "ScreenSettingsApplier (DX12 crash on focus loss).")]
    [SerializeField]
    private string[] _windowModeOptions =
    {
        "Fullscreen",
        "Windowed",
        "Borderless",
    };

    [Tooltip("FPS limits. Index 0 = no limit (-1 in Application.targetFrameRate). " +
             "The rest map directly to the numeric value.")]
    [SerializeField]
    private string[] _fpsLimitOptions =
    {
        "No limit",
        "30",
        "60",
        "120",
        "144",
    };

    [Tooltip("Graphics quality, in GraphicsQualityApplier's order: 0 Low, 1 Medium, 2 High.")]
    [SerializeField]
    private string[] _graphicsOptions =
    {
        "Low",
        "Medium",
        "High",
    };

    public event Action<int>  OnResolutionChanged;
    public event Action<int>  OnWindowModeChanged;
    public event Action<int>  OnFPSLimitChanged;
    public event Action<int>  OnGraphicsQualityChanged;
    public event Action<bool> OnVSyncChanged;

    private void Awake()
    {
        // Populate BEFORE subscribing listeners to avoid spurious onValueChanged on init.
        PopulateDropdown(_dropdownResolution, BuildResolutionOptions());
        PopulateDropdown(_dropdownWindowMode, _windowModeOptions);
        PopulateDropdown(_dropdownFPSLimit,   _fpsLimitOptions);
        PopulateDropdown(_dropdownGraphics,   _graphicsOptions);

        if (_dropdownResolution != null)
            _dropdownResolution.onValueChanged.AddListener(v => OnResolutionChanged?.Invoke(v));
        if (_dropdownWindowMode != null)
            _dropdownWindowMode.onValueChanged.AddListener(v => OnWindowModeChanged?.Invoke(v));
        if (_dropdownFPSLimit != null)
            _dropdownFPSLimit.onValueChanged.AddListener(v => OnFPSLimitChanged?.Invoke(v));
        if (_dropdownGraphics != null)
            _dropdownGraphics.onValueChanged.AddListener(v => OnGraphicsQualityChanged?.Invoke(v));
        if (_toggleVSync != null)
            _toggleVSync.onValueChanged.AddListener(v => OnVSyncChanged?.Invoke(v));
    }

    private void OnDestroy()
    {
        if (_dropdownResolution != null) _dropdownResolution.onValueChanged.RemoveAllListeners();
        if (_dropdownWindowMode != null) _dropdownWindowMode.onValueChanged.RemoveAllListeners();
        if (_dropdownFPSLimit != null)   _dropdownFPSLimit.onValueChanged.RemoveAllListeners();
        if (_dropdownGraphics != null)   _dropdownGraphics.onValueChanged.RemoveAllListeners();
        if (_toggleVSync != null)        _toggleVSync.onValueChanged.RemoveAllListeners();
    }

    public void Populate(SettingsModel model)
    {
        if (model == null) return;
        if (_dropdownResolution != null) _dropdownResolution.SetValueWithoutNotify(model.ResolutionIndex);
        if (_dropdownWindowMode != null) _dropdownWindowMode.SetValueWithoutNotify(model.WindowMode);
        if (_dropdownFPSLimit != null)   _dropdownFPSLimit.SetValueWithoutNotify(model.FPSLimit);
        if (_dropdownGraphics != null)   _dropdownGraphics.SetValueWithoutNotify(model.GraphicsQuality);
        if (_toggleVSync != null)        _toggleVSync.SetIsOnWithoutNotify(model.VSync);
    }

    private static string[] BuildResolutionOptions()
    {
        var sizes = ScreenSettingsApplier.AvailableResolutions;
        var labels = new string[sizes.Count];
        for (int i = 0; i < sizes.Count; i++)
            labels[i] = ScreenSettingsApplier.FormatResolution(sizes[i]);
        return labels;
    }

    private static void PopulateDropdown(TMP_Dropdown dropdown, string[] options)
    {
        if (dropdown == null || options == null) return;
        dropdown.ClearOptions();

        var optionData = new System.Collections.Generic.List<TMP_Dropdown.OptionData>(options.Length);
        foreach (string label in options)
            optionData.Add(new TMP_Dropdown.OptionData(label));

        dropdown.AddOptions(optionData);
    }
}
