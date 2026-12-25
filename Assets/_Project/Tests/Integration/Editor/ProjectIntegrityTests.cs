using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Checks over the project's assets rather than its code: the things that break a build or a run
/// without any compile error. Read-only — nothing is loaded into a scene and nothing is saved.
/// </summary>
public class ProjectIntegrityTests
{
    private const string ProjectRoot = "Assets/_Project";

    [Test]
    public void BuildScenes_AllExistOnDisk()
    {
        string[] missing = EditorBuildSettings.scenes
            .Where(s => s.enabled && !File.Exists(s.path))
            .Select(s => s.path)
            .ToArray();

        Assert.IsEmpty(missing, "Enabled build scenes that are not on disk:\n" + string.Join("\n", missing));
    }

    [Test]
    public void BuildScenes_StartWithBootstrapThenData()
    {
        string[] enabled = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();

        Assert.That(enabled.Length, Is.GreaterThanOrEqualTo(2));
        StringAssert.EndsWith("Bootstrap.unity", enabled[0], "Scene 0 must be the Bootstrap.");
        StringAssert.EndsWith("Data.unity", enabled[1], "Scene 1 must be Data, which every other scene depends on.");
    }

    [Test]
    public void InventoryItems_HaveUniqueNonEmptyIds()
    {
        var byId = new Dictionary<string, List<string>>();
        var empty = new List<string>();

        foreach (string guid in AssetDatabase.FindAssets("t:SO_InventoryItem", new[] { ProjectRoot }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var item = AssetDatabase.LoadAssetAtPath<SO_InventoryItem>(path);
            if (item == null) continue;

            if (string.IsNullOrWhiteSpace(item.ItemID)) { empty.Add(path); continue; }
            if (!byId.TryGetValue(item.ItemID, out List<string> paths)) byId[item.ItemID] = paths = new List<string>();
            paths.Add(path);
        }

        string[] duplicates = byId.Where(p => p.Value.Count > 1)
            .Select(p => $"{p.Key}: {string.Join(", ", p.Value)}")
            .ToArray();

        Assert.IsEmpty(empty, "Items with no itemID (the save and the ledger key on it):\n" + string.Join("\n", empty));
        Assert.IsEmpty(duplicates,
            "Items sharing an itemID — the save would restore the wrong one:\n" + string.Join("\n", duplicates));
    }

    [Test]
    public void ConsoleComments_AllFitInThreeLines()
    {
        FieldInfo entriesField = typeof(SO_ConsoleCommentBank).GetField("entries", BindingFlags.NonPublic | BindingFlags.Instance);
        FieldInfo prefixField = typeof(SO_ConsoleCommentBank).GetField("SamplePrefix", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.IsNotNull(entriesField, "SO_ConsoleCommentBank.entries was renamed: update this test.");
        string prefix = prefixField?.GetRawConstantValue() as string ?? "00:00 > ";

        var tooLong = new List<string>();
        string[] guids = AssetDatabase.FindAssets("t:SO_ConsoleCommentBank", new[] { ProjectRoot });
        Assert.IsNotEmpty(guids, "No comment bank found: the Architect would write nothing.");

        foreach (string guid in guids)
        {
            var bank = AssetDatabase.LoadAssetAtPath<SO_ConsoleCommentBank>(AssetDatabase.GUIDToAssetPath(guid));
            if (!(entriesField.GetValue(bank) is IList entries)) continue;

            foreach (object entry in entries)
            {
                if (entry == null) continue;
                if (!(entry.GetType().GetField("comments")?.GetValue(entry) is string[] comments)) continue;

                foreach (string comment in comments)
                    if (!string.IsNullOrWhiteSpace(comment) && !ConsoleFormat.Fits(prefix, comment, bank.CharsPerLine))
                        tooLong.Add($"{bank.name}: \"{comment}\"");
            }
        }

        Assert.IsEmpty(tooLong, "Comments longer than the console's 3 lines (they get cut with …):\n" +
                                string.Join("\n", tooLong));
    }

    [Test]
    public void ProjectPrefabs_HaveNoMissingScripts()
    {
        var broken = new List<string>();

        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { ProjectRoot }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) continue;

            foreach (Transform t in prefab.GetComponentsInChildren<Transform>(true))
            {
                if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) == 0) continue;
                broken.Add($"{path} › {t.name}");
                break; // one line per prefab is enough to find it
            }
        }

        Assert.IsEmpty(broken, "Prefabs with a missing script (a deleted or renamed class):\n" + string.Join("\n", broken));
    }

    [Test]
    public void GameScenes_HaveNoMissingScripts()
    {
        // Read as text: opening the scenes would replace whatever the user has open. A missing
        // script is a MonoBehaviour whose m_Script points at a guid with no asset behind it.
        var broken = new List<string>();
        var scriptGuid = new System.Text.RegularExpressions.Regex(@"m_Script: \{fileID: 11500000, guid: ([0-9a-f]{32})");

        foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes.Where(s => s.enabled && File.Exists(s.path)))
        {
            if (scene.path.Contains("/Dev/")) continue; // dev scenes are filtered out of the build
            var missing = new HashSet<string>();
            foreach (System.Text.RegularExpressions.Match m in scriptGuid.Matches(File.ReadAllText(scene.path)))
                if (string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(m.Groups[1].Value)))
                    missing.Add(m.Groups[1].Value);

            if (missing.Count > 0) broken.Add($"{scene.path}: {missing.Count} missing script guid(s)");
        }

        Assert.IsEmpty(broken, string.Join("\n", broken));
    }
}
