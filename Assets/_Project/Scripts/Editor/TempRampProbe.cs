using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;

// Temporary, one-off: gives the broken ramp into the Zona 2 bag pit a collider on its upper half
// only, so the player drops off halfway into a free fall. Delete after use.
public static class TempRampProbe
{
    private const string MeshAssetPath = "Assets/_Project/Prefabs/Environment/Bridges_stairs_2_UpperHalfCollider.asset";

    [MenuItem("Tools/Temp/Ramp Fix And Apply")]
    private static void FixAndApply()
    {
        var sb = new StringBuilder("[TempRampFix]\n");
        Mesh half = AssetDatabase.LoadAssetAtPath<Mesh>(MeshAssetPath);

        // 1) Put back the stair ramp that got the half collider by mistake (the other "(1)").
        GameObject wrong = null, target = null;
        foreach (GameObject go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (go.name != "Bridges_stairs_2 (1)" || go.scene != EditorSceneManagerActive()) continue;
            Vector3 p = go.transform.position;
            if (p.x > 200f && p.x < 210f && p.z > 35f && p.z < 45f) wrong = go;
            if (p.x > 185f && p.x < 197f && p.z > 18f && p.z < 26f) target = go;
        }

        if (wrong != null)
        {
            foreach (MeshCollider mc in wrong.GetComponents<MeshCollider>())
            {
                if (mc.sharedMesh == half && PrefabUtility.IsAddedComponentOverride(mc)) Undo.DestroyObjectImmediate(mc);
            }
            foreach (var removed in PrefabUtility.GetRemovedComponents(wrong))
            {
                sb.AppendLine($"restoring on stair ramp: {removed.assetComponent.GetType().Name}");
                removed.Revert();
            }
            sb.AppendLine("stair ramp now: " + Describe(wrong));
        }
        else sb.AppendLine("stair ramp not found");

        // 2) The ramp into the pit.
        if (target == null) { Write(sb.Append("pit ramp not found")); return; }
        foreach (Collider old in target.GetComponents<Collider>()) Undo.DestroyObjectImmediate(old);
        MeshCollider added = Undo.AddComponent<MeshCollider>(target);
        added.sharedMesh = half;
        added.convex = false;
        EditorUtility.SetDirty(target);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(target.scene);
        Physics.SyncTransforms();
        sb.AppendLine("pit ramp now: " + Describe(target));

        Transform t = target.transform;
        foreach (float lz in new[] { 2.5f, 1.0f, 0.2f, -0.3f, -1.5f, -2.6f })
        {
            Vector3 from = t.TransformPoint(new Vector3(0f, 0f, lz)) + Vector3.up * 6f;
            if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, 20f, ~0, QueryTriggerInteraction.Ignore))
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "down at localZ {0,5:F1} ({1:F2},{2:F2}): {3} y={4:F2}",
                    lz, from.x, from.z, hit.collider.name, hit.point.y));
        }

        Vector3 lowCentre = t.TransformPoint(new Vector3(0f, 1.5f, -1.5f));
        foreach (Collider c in Physics.OverlapBox(lowCentre, new Vector3(1.4f, 2.5f, 1.8f), t.rotation, ~0, QueryTriggerInteraction.Collide))
            sb.AppendLine($"near lower half: {Path(c.transform)} [{c.GetType().Name}] layer={LayerMask.LayerToName(c.gameObject.layer)} trigger={c.isTrigger} c={V(c.bounds.center)} s={V(c.bounds.size)}");

        Write(sb);
    }

    private static UnityEngine.SceneManagement.Scene EditorSceneManagerActive() =>
        UnityEngine.SceneManagement.SceneManager.GetActiveScene();

    private static string Describe(GameObject go)
    {
        var sb = new StringBuilder($"{go.name} id={go.GetInstanceID()} pos={V(go.transform.position)}");
        foreach (Collider c in go.GetComponents<Collider>())
        {
            string mesh = c is MeshCollider m ? (m.sharedMesh != null ? m.sharedMesh.name : "null") : "-";
            sb.Append($" | {c.GetType().Name} mesh={mesh} added={PrefabUtility.IsAddedComponentOverride(c)} bounds c={V(c.bounds.center)} s={V(c.bounds.size)}");
        }
        sb.Append($" | removed={PrefabUtility.GetRemovedComponents(go).Count}");
        return sb.ToString();
    }

    private static void Write(StringBuilder sb) => System.IO.File.WriteAllText("Temp/ramp_probe.txt", sb.ToString());
    private static string V(Vector3 v) => string.Format(CultureInfo.InvariantCulture, "({0:F2}, {1:F2}, {2:F2})", v.x, v.y, v.z);
    private static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;
}
