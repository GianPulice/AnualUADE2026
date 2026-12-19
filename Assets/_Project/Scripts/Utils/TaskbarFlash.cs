using UnityEngine;

/// <summary>
/// A taskbar button's flash, pure so it can be tested: lit for the first half of every cycle of
/// <c>hz</c>, for <c>duration</c> seconds, then off.
/// </summary>
public static class TaskbarFlash
{
    public static bool IsLit(float elapsed, float hz, float duration)
    {
        if (duration <= 0f || elapsed < 0f || elapsed >= duration) return false;
        return Mathf.Repeat(elapsed * Mathf.Max(hz, 0f), 1f) < 0.5f;
    }
}
