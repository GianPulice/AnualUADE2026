using System;
using UnityEngine;

/// <summary>A line the Architect wrote in his console: the time on his clock and what he wrote
/// (plain text; the console view adds the prompt and the wrapping).</summary>
public readonly struct ConsoleComment
{
    public readonly string Time;
    public readonly string Text;

    public ConsoleComment(string time, string text)
    {
        Time = time;
        Text = text;
    }
}

/// <summary>
/// The Architect's console comments (<see cref="ConsoleCommentDirector"/> writes them; the taskbar's
/// popup and <see cref="ConsoleLog"/> read them). Not the voice: that is ArchitectEvents.
/// </summary>
public static class ConsoleEvents
{
    public static event Action<ConsoleComment> OnCommentPosted;

    public static void Post(ConsoleComment comment) => OnCommentPosted?.Invoke(comment);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => OnCommentPosted = null;
}
