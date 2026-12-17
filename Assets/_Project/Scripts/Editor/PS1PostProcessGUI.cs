using UnityEditor;
using UnityEngine;

/// <summary>
/// Inspector for PS1_PostProcess_HLSL.shader: a property display name "Label|Tooltip" is drawn
/// as Label with that tooltip. Drawers and decorators ([Toggle], [Header]) still apply.
/// </summary>
public class PS1PostProcessGUI : ShaderGUI
{
    public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
    {
        materialEditor.SetDefaultGUIWidths();

        foreach (MaterialProperty prop in properties)
        {
            if ((prop.propertyFlags & UnityEngine.Rendering.ShaderPropertyFlags.HideInInspector) != 0)
                continue;

            string name = prop.displayName;
            int split = name.IndexOf('|');
            var label = split < 0
                ? new GUIContent(name)
                : new GUIContent(name.Substring(0, split).Trim(), name.Substring(split + 1).Trim());

            materialEditor.ShaderProperty(prop, label);
        }
    }
}
