/// <summary>What a save slot holds on disk, as the menu has to treat it.</summary>
public enum SaveSlotState
{
    /// <summary>No save: no file, or only a first save that was cut short. New Game may take it.</summary>
    Empty,

    /// <summary>A complete save of a version this build reads.</summary>
    Readable,

    /// <summary>
    /// A file is there but this build cannot use it (corrupt, from a newer version, another slot's).
    /// Never loaded and never taken as empty: New Game must not overwrite what it cannot read.
    /// </summary>
    Unreadable,
}

/// <summary>Which file of a slot a read uses.</summary>
public enum SaveFileSource
{
    None,

    /// <summary>The slot's own file.</summary>
    Main,

    /// <summary>
    /// The <c>.tmp</c> a write leaves before it replaces the main file. Read only when the main file
    /// is missing: the replace fallback (delete, then rename) was cut between its two steps.
    /// </summary>
    Temp,
}

/// <summary>
/// The pure part of reading a save slot, so it can be tested without files: which file to read and
/// what the slot counts as once that file has been parsed and checked. The file access itself is
/// SaveFileStore's.
/// </summary>
public static class SaveSlotRules
{
    /// <summary>The main file when there is one; the <c>.tmp</c> only in its place.</summary>
    public static SaveFileSource PickSource(bool mainExists, bool tempExists)
    {
        if (mainExists) return SaveFileSource.Main;
        return tempExists ? SaveFileSource.Temp : SaveFileSource.None;
    }

    public static bool IsSupportedVersion(int version, int currentVersion) => version >= 1 && version <= currentVersion;

    /// <summary>
    /// Why a parsed save cannot be used, or null when it can. <paramref name="parsed"/> false = the
    /// file did not parse into a save at all.
    /// </summary>
    public static string Problem(bool parsed, int version, int currentVersion, int fileSlotIndex, int slotIndex,
                                 string levelId, string sceneGroupLabel)
    {
        if (!parsed) return "empty or corrupt file";
        if (!IsSupportedVersion(version, currentVersion)) return $"unsupported version {version}";
        if (fileSlotIndex != slotIndex) return $"belongs to slot {fileSlotIndex}";
        if (string.IsNullOrWhiteSpace(levelId)) return "no level";
        if (string.IsNullOrWhiteSpace(sceneGroupLabel)) return "no scene group";
        return null;
    }

    /// <summary>
    /// What the slot is. A file that is there and fails is Unreadable, never Empty — with one
    /// exception: a <c>.tmp</c> with no main file beside it that does not even parse is a first save
    /// cut short mid-write, so there never was a save in the slot.
    /// </summary>
    /// <param name="problem">From <see cref="Problem"/> (or the read error); null = a valid save.</param>
    public static SaveSlotState Classify(SaveFileSource source, bool parsed, string problem)
    {
        if (source == SaveFileSource.None) return SaveSlotState.Empty;
        if (problem == null) return SaveSlotState.Readable;
        if (source == SaveFileSource.Temp && !parsed) return SaveSlotState.Empty;
        return SaveSlotState.Unreadable;
    }
}
