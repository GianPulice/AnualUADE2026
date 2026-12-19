/// <summary>
/// Which of a trigger's comments the Architect writes, pure so it can be tested. He repeats
/// himself, but only now and then: with <c>repeatChance</c> the comment used last time comes out
/// again; otherwise it is any of the others. The two rolls are 0..1 random numbers the caller draws,
/// so the choice itself is deterministic.
/// </summary>
public static class ConsoleVariantPicker
{
    public static int Pick(int count, int lastIndex, float repeatChance, float rollRepeat, float rollIndex)
    {
        if (count <= 1) return 0;

        float roll = rollIndex < 0f ? 0f : rollIndex >= 1f ? 0.9999f : rollIndex;
        bool hasLast = lastIndex >= 0 && lastIndex < count;
        if (!hasLast) return (int)(roll * count);
        if (rollRepeat < repeatChance) return lastIndex;

        int pick = (int)(roll * (count - 1));
        return pick >= lastIndex ? pick + 1 : pick;
    }
}
