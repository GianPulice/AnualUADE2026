using System.Collections.Generic;

/// <summary>How much a comment matters to the Architect: optional ones are dropped when he wrote
/// something a moment ago; important ones wait their turn.</summary>
public enum ConsolePriority { Optional, Important }

/// <summary>
/// The pacing of the Architect's console, pure so it can be tested: one comment at a time and at
/// least <see cref="MinGapSeconds"/> between two. An optional comment offered inside the gap is
/// dropped; an important one waits. At most <c>capacity</c> wait; when full the oldest optional goes
/// first, then the oldest of all. The caller can change the gap after each comment (it rolls it).
/// </summary>
public sealed class ConsoleQueue
{
    private readonly int capacity;
    private readonly List<(int id, ConsolePriority priority)> waiting = new List<(int, ConsolePriority)>();
    private float lastShown = float.NegativeInfinity;

    public ConsoleQueue(float minGapSeconds, int capacity)
    {
        MinGapSeconds = minGapSeconds;
        this.capacity = capacity < 1 ? 1 : capacity;
    }

    public float MinGapSeconds { get; set; }

    private bool InGap(float now) => now - lastShown < MinGapSeconds;

    /// <summary>Offers comment <paramref name="id"/>. False when it was dropped.</summary>
    public bool Offer(int id, ConsolePriority priority, float now) => Offer(id, priority, now, out _);

    /// <summary>
    /// Offers comment <paramref name="id"/>. False when it was dropped. <paramref name="evictedId"/> is
    /// the comment taken out to make room, or -1: the caller forgets only that one.
    /// </summary>
    public bool Offer(int id, ConsolePriority priority, float now, out int evictedId)
    {
        evictedId = -1;
        if (priority == ConsolePriority.Optional && InGap(now)) return false;

        if (waiting.Count >= capacity)
        {
            int victim = waiting.FindIndex(w => w.priority == ConsolePriority.Optional);
            if (victim < 0) victim = 0;
            evictedId = waiting[victim].id;
            waiting.RemoveAt(victim);
        }

        waiting.Add((id, priority));
        return true;
    }

    /// <summary>The next comment to show now, taken off the queue; false while in the gap or empty.</summary>
    public bool TryNext(float now, out int id)
    {
        id = 0;
        if (waiting.Count == 0 || InGap(now)) return false;

        id = waiting[0].id;
        waiting.RemoveAt(0);
        return true;
    }

    /// <summary>A comment went on screen at <paramref name="now"/>: the gap starts from here.</summary>
    public void MarkShown(float now) => lastShown = now;

    public void Clear()
    {
        waiting.Clear();
        lastShown = float.NegativeInfinity;
    }
}
