using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Everything the Architect has written in his console this run, oldest first, for whoever wants
/// the whole log (the ledger's console block, stage C). Static and fed by
/// <see cref="ConsoleEvents.OnCommentPosted"/>; a new session empties it
/// (<see cref="GameSession.OnNewSessionStarting"/>).
/// </summary>
public static class ConsoleLog
{
    private const int Capacity = 200;
    private static readonly List<ConsoleComment> entries = new List<ConsoleComment>();

    public static IReadOnlyList<ConsoleComment> Entries => entries;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => entries.Clear();

    // After SubsystemRegistration, where ConsoleEvents and GameSession clear their own events:
    // hooking up in that same phase could be wiped, depending on the order (same as GameResultManager).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
    private static void Hook()
    {
        ConsoleEvents.OnCommentPosted -= Add;
        ConsoleEvents.OnCommentPosted += Add;
        GameSession.OnNewSessionStarting -= entries.Clear;
        GameSession.OnNewSessionStarting += entries.Clear;
    }

    private static void Add(ConsoleComment comment)
    {
        if (entries.Count >= Capacity) entries.RemoveAt(0);
        entries.Add(comment);
    }
}
