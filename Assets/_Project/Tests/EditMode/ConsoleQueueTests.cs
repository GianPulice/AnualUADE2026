using NUnit.Framework;

/// <summary>
/// The Architect's console pacing: one comment at a time, a gap between them. Optional comments
/// that come inside the gap are dropped; important ones wait their turn (two at most).
/// </summary>
public class ConsoleQueueTests
{
    private const float Gap = 30f;

    private static ConsoleQueue Shown(float at)
    {
        var queue = new ConsoleQueue(Gap, 2);
        Assert.IsTrue(queue.Offer(1, ConsolePriority.Optional, at));
        Assert.IsTrue(queue.TryNext(at, out _));
        queue.MarkShown(at);
        return queue;
    }

    [Test]
    public void Optional_WithinGap_IsDropped()
    {
        ConsoleQueue queue = Shown(0f);
        Assert.IsFalse(queue.Offer(2, ConsolePriority.Optional, 10f));
        Assert.IsFalse(queue.TryNext(40f, out _));
    }

    [Test]
    public void Important_WithinGap_IsQueued()
    {
        ConsoleQueue queue = Shown(0f);
        Assert.IsTrue(queue.Offer(2, ConsolePriority.Important, 10f));
        Assert.IsTrue(queue.TryNext(31f, out int id));
        Assert.AreEqual(2, id);
    }

    [Test]
    public void Capacity_DropsOldestOptional()
    {
        var queue = new ConsoleQueue(Gap, 2);
        queue.Offer(1, ConsolePriority.Optional, 0f);
        queue.Offer(2, ConsolePriority.Important, 0f);
        queue.Offer(3, ConsolePriority.Important, 0f);

        Assert.IsTrue(queue.TryNext(0f, out int first));
        queue.MarkShown(0f);
        Assert.IsTrue(queue.TryNext(Gap, out int second));
        Assert.AreEqual(2, first);
        Assert.AreEqual(3, second);
    }

    [Test]
    public void TryNext_RespectsGap()
    {
        ConsoleQueue queue = Shown(0f);
        queue.Offer(2, ConsolePriority.Important, 5f);
        Assert.IsFalse(queue.TryNext(29f, out _));
        Assert.IsTrue(queue.TryNext(30f, out _));
    }

    [Test]
    public void Clear_Empties()
    {
        var queue = new ConsoleQueue(Gap, 2);
        queue.Offer(1, ConsolePriority.Important, 0f);
        queue.Clear();
        Assert.IsFalse(queue.TryNext(100f, out _));
    }

    [Test]
    public void Offer_Full_ReportsTheOptionalItEvicted()
    {
        var queue = new ConsoleQueue(30f, 2);
        queue.Offer(0, ConsolePriority.Important, 0f, out _);
        queue.Offer(1, ConsolePriority.Optional, 0f, out _);

        Assert.IsTrue(queue.Offer(2, ConsolePriority.Important, 0f, out int evicted));
        Assert.AreEqual(1, evicted);
        Assert.IsTrue(queue.TryNext(0f, out int next));
        Assert.AreEqual(0, next);
    }

    [Test]
    public void Offer_NotFull_EvictsNothing()
    {
        var queue = new ConsoleQueue(30f, 2);
        Assert.IsTrue(queue.Offer(0, ConsolePriority.Important, 0f, out int evicted));
        Assert.AreEqual(-1, evicted);
    }
}
