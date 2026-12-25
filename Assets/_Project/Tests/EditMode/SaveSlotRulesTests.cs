using NUnit.Framework;

/// <summary>
/// How a save slot reads: which file is used (the main one, the <c>.tmp</c> only in its place) and
/// what the slot counts as. A file that is there and fails must never read as empty, or New Game
/// would overwrite it.
/// </summary>
public class SaveSlotRulesTests
{
    private const int Current = 2;

    [Test]
    public void PickSource_NoFiles_IsNone() =>
        Assert.AreEqual(SaveFileSource.None, SaveSlotRules.PickSource(false, false));

    [Test]
    public void PickSource_MainWins_OverTemp() =>
        Assert.AreEqual(SaveFileSource.Main, SaveSlotRules.PickSource(true, true));

    [Test]
    public void PickSource_OnlyTemp_IsTemp() =>
        Assert.AreEqual(SaveFileSource.Temp, SaveSlotRules.PickSource(false, true));

    [Test]
    public void Problem_ValidSave_IsNull() =>
        Assert.IsNull(SaveSlotRules.Problem(true, 2, Current, 3, 3, "zone_2", "Zona2"));

    [Test]
    public void Problem_OlderSupportedVersion_IsNull() =>
        Assert.IsNull(SaveSlotRules.Problem(true, 1, Current, 3, 3, "zone_2", "Zona2"));

    [Test]
    public void Problem_NotParsed_IsReported() =>
        Assert.IsNotNull(SaveSlotRules.Problem(false, 0, Current, 0, 3, null, null));

    [Test]
    public void Problem_NewerVersion_IsReported() =>
        Assert.IsNotNull(SaveSlotRules.Problem(true, Current + 1, Current, 3, 3, "zone_2", "Zona2"));

    [Test]
    public void Problem_VersionZero_IsReported() =>
        Assert.IsNotNull(SaveSlotRules.Problem(true, 0, Current, 3, 3, "zone_2", "Zona2"));

    [Test]
    public void Problem_OtherSlot_IsReported() =>
        Assert.IsNotNull(SaveSlotRules.Problem(true, 2, Current, 4, 3, "zone_2", "Zona2"));

    [Test]
    public void Problem_NoLevel_IsReported() =>
        Assert.IsNotNull(SaveSlotRules.Problem(true, 2, Current, 3, 3, " ", "Zona2"));

    [Test]
    public void Problem_NoSceneGroup_IsReported() =>
        Assert.IsNotNull(SaveSlotRules.Problem(true, 2, Current, 3, 3, "zone_2", ""));

    [Test]
    public void Classify_NoFile_IsEmpty() =>
        Assert.AreEqual(SaveSlotState.Empty, SaveSlotRules.Classify(SaveFileSource.None, false, "anything"));

    [Test]
    public void Classify_ValidMain_IsReadable() =>
        Assert.AreEqual(SaveSlotState.Readable, SaveSlotRules.Classify(SaveFileSource.Main, true, null));

    [Test]
    public void Classify_ValidTemp_IsReadable() =>
        Assert.AreEqual(SaveSlotState.Readable, SaveSlotRules.Classify(SaveFileSource.Temp, true, null));

    [Test]
    public void Classify_CorruptMain_IsUnreadable_NotEmpty() =>
        Assert.AreEqual(SaveSlotState.Unreadable, SaveSlotRules.Classify(SaveFileSource.Main, false, "corrupt"));

    [Test]
    public void Classify_NewerVersionMain_IsUnreadable_NotEmpty() =>
        Assert.AreEqual(SaveSlotState.Unreadable,
            SaveSlotRules.Classify(SaveFileSource.Main, true, "unsupported version 3"));

    [Test]
    public void Classify_NewerVersionTemp_IsUnreadable() =>
        Assert.AreEqual(SaveSlotState.Unreadable,
            SaveSlotRules.Classify(SaveFileSource.Temp, true, "unsupported version 3"));

    [Test]
    public void Classify_HalfWrittenTempAlone_IsEmpty() =>
        Assert.AreEqual(SaveSlotState.Empty, SaveSlotRules.Classify(SaveFileSource.Temp, false, "corrupt"));
}
