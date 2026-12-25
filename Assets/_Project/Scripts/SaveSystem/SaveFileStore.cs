using System;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Reads, writes and deletes the save slots on disk: one JSON file per slot in
/// <c>Application.persistentDataPath/Saves/slot_NN.json</c>. Its one job — what goes in a save and
/// when is <see cref="SaveGame"/>'s.
///
/// Writes are atomic: the JSON goes to a <c>.tmp</c> file first (flushed to disk) and only replaces
/// the real file once it is complete, so closing the game (or a crash) mid-write leaves the previous
/// save intact instead of a half-written one. The <c>.tmp</c> is read only when the real file is
/// missing: the replace fallback (delete, then rename) was cut between its two steps.
///
/// Reads never throw, and tell three cases apart (<see cref="SaveSlotState"/>, decided by
/// <see cref="SaveSlotRules"/>): no save, a save, and a file that is there but cannot be used
/// (corrupt, newer version). That last one says why in the console and is never treated as an
/// empty slot, so New Game cannot overwrite it.
/// </summary>
public static class SaveFileStore
{
    private const string FolderName = "Saves";
    private const string TempSuffix = ".tmp";

    /// <summary>Slots are 1-based, like the cards. Anything outside this range is refused.</summary>
    public const int MaxSlotIndex = 99;

    private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

    public static string Folder => Path.Combine(Application.persistentDataPath, FolderName);

    public static bool IsValidSlot(int slotIndex) => slotIndex >= 1 && slotIndex <= MaxSlotIndex;

    public static string PathFor(int slotIndex) => Path.Combine(Folder, $"slot_{slotIndex:00}.json");

    public static bool Write(int slotIndex, SaveData data)
    {
        if (!IsValidSlot(slotIndex) || data == null)
        {
            Debug.LogError($"[{nameof(SaveFileStore)}] Write refused: slot {slotIndex}, data {(data == null ? "null" : "ok")}.");
            return false;
        }

        string path = PathFor(slotIndex);
        string tempPath = path + TempSuffix;

        try
        {
            Directory.CreateDirectory(Folder);

            data.version = SaveData.CurrentVersion;
            data.slotIndex = slotIndex;
            WriteFlushed(tempPath, JsonUtility.ToJson(data, true));

            ReplaceWithTemp(tempPath, path);
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError($"[{nameof(SaveFileStore)}] Could not write slot {slotIndex} to '{path}': {e.Message}");
            // With the real file gone (the replace fallback deleted it and the rename failed) the
            // .tmp is the only copy of the save: it stays, and the next read takes it.
            if (File.Exists(path)) TryDelete(tempPath);
            return false;
        }
    }

    /// <returns>true only for a complete, valid save of this slot.</returns>
    public static bool TryRead(int slotIndex, out SaveData data) => Read(slotIndex, out data) == SaveSlotState.Readable;

    /// <summary>
    /// What the slot holds. <paramref name="data"/> is set only for <see cref="SaveSlotState.Readable"/>.
    /// </summary>
    public static SaveSlotState Read(int slotIndex, out SaveData data)
    {
        data = null;
        if (!IsValidSlot(slotIndex)) return SaveSlotState.Empty;

        string path = PathFor(slotIndex);
        string tempPath = path + TempSuffix;
        SaveFileSource source = SaveSlotRules.PickSource(File.Exists(path), File.Exists(tempPath));
        if (source == SaveFileSource.None) return SaveSlotState.Empty;

        string readPath = source == SaveFileSource.Main ? path : tempPath;
        SaveData read = null;
        bool parsed = false;
        string problem;
        try
        {
            read = JsonUtility.FromJson<SaveData>(File.ReadAllText(readPath, Utf8NoBom));
            parsed = read != null;
            problem = Validate(read, slotIndex);
        }
        catch (Exception e)
        {
            problem = e.Message;
        }

        SaveSlotState state = SaveSlotRules.Classify(source, parsed, problem);
        switch (state)
        {
            case SaveSlotState.Readable:
                if (source == SaveFileSource.Temp)
                    Debug.LogWarning($"[{nameof(SaveFileStore)}] Slot {slotIndex} has no save file, only its " +
                                     $"complete .tmp (a replace was cut short): read from '{readPath}'.");
                data = read;
                break;
            case SaveSlotState.Unreadable:
                Debug.LogWarning($"[{nameof(SaveFileStore)}] Slot {slotIndex} cannot be read ({problem}): kept, " +
                                 $"shown as unavailable and never taken as empty. '{readPath}'.");
                break;
            default:
                Debug.LogWarning($"[{nameof(SaveFileStore)}] Slot {slotIndex}: only a half-written .tmp ({problem}), " +
                                 $"a first save cut short. The slot is empty. '{readPath}'.");
                break;
        }
        return state;
    }

    /// <returns>false only when a file was there and could not be deleted.</returns>
    public static bool Delete(int slotIndex)
    {
        if (!IsValidSlot(slotIndex)) return false;

        string path = PathFor(slotIndex);
        bool ok = TryDelete(path);
        TryDelete(path + TempSuffix);
        return ok;
    }

    private static string Validate(SaveData data, int slotIndex)
    {
        string problem = data == null
            ? SaveSlotRules.Problem(false, 0, SaveData.CurrentVersion, 0, slotIndex, null, null)
            : SaveSlotRules.Problem(true, data.version, SaveData.CurrentVersion, data.slotIndex, slotIndex,
                                    data.levelId, data.sceneGroupLabel);
        if (problem != null) return problem;

        data.modules ??= new System.Collections.Generic.List<SavedModule>();
        data.puzzles ??= new SavedPuzzleState();
        return null;
    }

    // Flushed through to the disk before the replace: the rename must not publish a file whose
    // bytes are still in a buffer.
    private static void WriteFlushed(string path, string text)
    {
        using (FileStream stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
        using (StreamWriter writer = new StreamWriter(stream, Utf8NoBom))
        {
            writer.Write(text);
            writer.Flush();
            stream.Flush(true);
        }
    }

    private static void ReplaceWithTemp(string tempPath, string path)
    {
        if (!File.Exists(path))
        {
            File.Move(tempPath, path);
            return;
        }

        try
        {
            File.Replace(tempPath, path, null);
        }
        catch (Exception e) when (e is PlatformNotSupportedException || e is IOException)
        {
            // Some file systems have no atomic replace. The temp file is complete at this point,
            // so the window where only the .tmp holds the save is a single delete + rename, and a
            // read in it (or after a crash in it) takes the .tmp.
            File.Delete(path);
            File.Move(tempPath, path);
        }
    }

    private static bool TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError($"[{nameof(SaveFileStore)}] Could not delete '{path}': {e.Message}");
            return false;
        }
    }
}
