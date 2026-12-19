using NUnit.Framework;

/// <summary>
/// A taskbar button's flash: lit for the first half of each cycle, for a set time, then off.
/// </summary>
public class TaskbarFlashTests
{
    [Test]
    public void IsLit_StartsLit() => Assert.IsTrue(TaskbarFlash.IsLit(0f, 4f, 2f));

    [Test]
    public void IsLit_DarkHalf() => Assert.IsFalse(TaskbarFlash.IsLit(0.15f, 4f, 2f));

    [Test]
    public void IsLit_OffAfterDuration() => Assert.IsFalse(TaskbarFlash.IsLit(2f, 4f, 2f));

    [Test]
    public void IsLit_ZeroDuration_Off() => Assert.IsFalse(TaskbarFlash.IsLit(0f, 4f, 0f));
}
