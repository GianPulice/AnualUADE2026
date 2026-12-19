using NUnit.Framework;

/// <summary>
/// Which of a trigger's comments the Architect writes: any of them, but the one he just used only
/// now and then (a repeat chance, not never).
/// </summary>
public class ConsoleVariantPickerTests
{
    [Test]
    public void Pick_SingleVariant_IsZero() => Assert.AreEqual(0, ConsoleVariantPicker.Pick(1, 0, 0.15f, 0.9f, 0.5f));

    [Test]
    public void Pick_NoRepeatRoll_AvoidsLast()
    {
        for (float roll = 0f; roll < 1f; roll += 0.05f)
            Assert.AreNotEqual(1, ConsoleVariantPicker.Pick(3, 1, 0.15f, 0.9f, roll));
    }

    [Test]
    public void Pick_RepeatRoll_ReturnsLast()
    {
        // The repeat chance is the chance of the same comment again, not of a free pick.
        for (float roll = 0f; roll < 1f; roll += 0.05f)
            Assert.AreEqual(1, ConsoleVariantPicker.Pick(3, 1, 0.15f, 0.1f, roll));
    }

    [Test]
    public void Pick_StaysInRange()
    {
        for (float roll = 0f; roll <= 1f; roll += 0.1f)
        {
            int index = ConsoleVariantPicker.Pick(4, 3, 0.15f, 0.9f, roll);
            Assert.GreaterOrEqual(index, 0);
            Assert.Less(index, 4);
        }
    }

    [Test]
    public void Pick_NoLast_AnyIndex() => Assert.AreEqual(2, ConsoleVariantPicker.Pick(3, -1, 0.15f, 0.9f, 0.9f));
}
