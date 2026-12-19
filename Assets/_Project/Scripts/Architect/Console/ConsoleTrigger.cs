/// <summary>
/// What the Architect comments on in his console. Serialized by index in SO_ConsoleCommentBank:
/// append new values at the end, never in the middle.
/// </summary>
public enum ConsoleTrigger
{
    ItemPicked,
    PuzzleSolved,
    ModuleStarted,
    ModuleExploded,
    ModuleDisarmed,
    ChaseStarted,
    ChaseEnded,
    Hidden,
    Captured,
    AreaEntered,
    Idle,
    Ambient,
    Wandering,
    TimerLow,
    /// <summary>The player picked up a key (an item of <see cref="ItemCategory.Key"/>). Falls back to ItemPicked when the bank has none.</summary>
    KeyPicked,
    /// <summary>The player dropped at least FallCommentMeters in a fall (<see cref="PlayerEvents.OnLanded"/>).</summary>
    HighFall,
}
