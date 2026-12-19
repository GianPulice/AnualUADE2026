using NUnit.Framework;

/// <summary>The ledger's STATUS · TIME column and its zone header counts.</summary>
public class LedgerTextTests
{
    [Test]
    public void Status_Retrieved_ShowsClockTime() =>
        Assert.AreEqual("RETRIEVED 02:14", LedgerText.Status(true, false, 2 * 3600 + 14 * 60));

    [Test]
    public void Status_Awaiting_ShowsDashes() =>
        Assert.AreEqual("AWAITING  --:--", LedgerText.Status(false, false, null));

    [Test]
    public void Status_New_ReplacesTheWord() =>
        Assert.AreEqual("NEW       02:00", LedgerText.Status(true, true, 7200f));

    [Test]
    public void Status_AlwaysSameWidth()
    {
        Assert.AreEqual(LedgerText.StatusWidth, LedgerText.Status(true, false, 0f).Length);
        Assert.AreEqual(LedgerText.StatusWidth, LedgerText.Status(false, false, null).Length);
        Assert.AreEqual(LedgerText.StatusWidth, LedgerText.Status(true, true, 0f).Length);
    }

    [Test]
    public void Count_IsZeroPadded() => Assert.AreEqual("04/14", LedgerText.Count(4, 14));
}
