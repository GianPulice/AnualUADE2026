using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What the Architect writes in his console, for the game designer. Each entry is a moment
/// (<see cref="ConsoleTrigger"/>) and the comments he may write then, as plain text: no time, no
/// "&gt;", no line breaks. The console adds all of that (time from the taskbar clock, the prompt,
/// the wrapping to the window, the typing and the cursor) and never shows more than three lines;
/// a comment that would not fit gets a warning in the Inspector.
///
/// He is enjoying himself: he mocks, laughs and calls the player stupid. He also writes on his own
/// now and then (<see cref="ConsoleTrigger.Ambient"/>), and he may repeat himself, but only
/// sometimes (<see cref="repeatChance"/>).
/// </summary>
[CreateAssetMenu(menuName = "WIRED/Architect/Console Comment Bank", fileName = "SO_ConsoleCommentBank")]
public class SO_ConsoleCommentBank : ScriptableObject
{
    [Serializable]
    public class Entry
    {
        [Tooltip("When he writes it.")]
        public ConsoleTrigger trigger;

        [Tooltip("Optional: only for this item ID, puzzle ID or area label. Empty = any. An entry " +
                 "with an ID is preferred over the general one of the same trigger.")]
        public string matchId;

        [Tooltip("Important comments wait their turn if he wrote something a moment ago; optional " +
                 "ones are simply skipped.")]
        public ConsolePriority priority = ConsolePriority.Optional;

        [Tooltip("The comments, plain text. One is picked each time.")]
        [TextArea(2, 4)] public string[] comments = Array.Empty<string>();

        [NonSerialized] public int lastPicked = -1;
    }

    [SerializeField] private List<Entry> entries = new List<Entry>();

    [Header("Pacing")]
    [Tooltip("Seconds between two comments: a random value in this range after each one.")]
    [SerializeField] private Vector2 gapSeconds = new Vector2(25f, 35f);

    [Tooltip("Chance (0..1) that the comment he just used comes out again.")]
    [SerializeField, Range(0f, 1f)] private float repeatChance = 0.15f;

    [Tooltip("Seconds without a comment before he writes something on his own (Ambient), random in this range.")]
    [SerializeField] private Vector2 ambientSeconds = new Vector2(90f, 180f);

    [Tooltip("Seconds the player stands still before Idle.")]
    [SerializeField, Min(1f)] private float idleSeconds = 45f;

    [Tooltip("Seconds of walking about with no puzzle solved before Wandering (he laughs).")]
    [SerializeField, Min(1f)] private float wanderingSeconds = 600f;

    [Tooltip("Metres the player has to drop in a fall for HighFall (he laughs). The knockdown is 2 m; " +
             "lower than that the comment still comes, the fall just does not knock them over.")]
    [SerializeField, Min(0.1f)] private float fallCommentMeters = 1.5f;

    [Tooltip("Seconds left on the running module for TimerLow.")]
    [SerializeField, Min(1f)] private float timerLowSeconds = 180f;

    [Header("Layout")]
    [Tooltip("Characters per line of the console window (set by its width with the mono font).")]
    [SerializeField, Min(10)] private int charsPerLine = 48;

    public Vector2 GapSeconds => gapSeconds;
    public float RepeatChance => repeatChance;
    public Vector2 AmbientSeconds => ambientSeconds;
    public float IdleSeconds => idleSeconds;
    public float WanderingSeconds => wanderingSeconds;
    public float FallCommentMeters => fallCommentMeters;
    public float TimerLowSeconds => timerLowSeconds;
    public int CharsPerLine => charsPerLine;

    // The widest prefix the console writes ("00:00 > ").
    private const string SamplePrefix = "00:00 > ";

    /// <summary>A comment chosen by <see cref="TryPick"/>, not yet on screen.</summary>
    public readonly struct Choice
    {
        public readonly string Text;
        public readonly ConsolePriority Priority;
        internal readonly Entry Entry;
        internal readonly int Index;

        internal Choice(string text, ConsolePriority priority, Entry entry, int index)
        {
            Text = text;
            Priority = priority;
            Entry = entry;
            Index = index;
        }
    }

    /// <summary>
    /// A comment for <paramref name="trigger"/>: an entry matching <paramref name="id"/> first, the
    /// general one (empty matchId) otherwise. False when there is none. Nothing is remembered until
    /// <see cref="Commit"/>: a comment the console drops does not count as the last one used.
    /// </summary>
    public bool TryPick(ConsoleTrigger trigger, string id, out Choice choice)
    {
        choice = default;

        Entry entry = Find(trigger, id) ?? Find(trigger, null);
        if (entry == null || entry.comments == null || entry.comments.Length == 0) return false;

        int index = ConsoleVariantPicker.Pick(entry.comments.Length, entry.lastPicked, repeatChance,
                                              UnityEngine.Random.value, UnityEngine.Random.value);
        string text = entry.comments[index];
        if (string.IsNullOrWhiteSpace(text)) return false;

        choice = new Choice(text, entry.priority, entry, index);
        return true;
    }

    /// <summary>The chosen comment went on screen: it is now the last one used of its entry.</summary>
    public void Commit(Choice choice)
    {
        if (choice.Entry != null) choice.Entry.lastPicked = choice.Index;
    }

    /// <summary>Forgets which comment came out last (a new run).</summary>
    public void ResetMemory()
    {
        foreach (Entry entry in entries) entry.lastPicked = -1;
    }

    private Entry Find(ConsoleTrigger trigger, string id)
    {
        bool general = string.IsNullOrEmpty(id);
        foreach (Entry entry in entries)
        {
            if (entry.trigger != trigger) continue;
            bool entryGeneral = string.IsNullOrEmpty(entry.matchId);
            if (general ? entryGeneral : (!entryGeneral && string.Equals(entry.matchId, id, StringComparison.OrdinalIgnoreCase)))
                return entry;
        }
        return null;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (gapSeconds.y < gapSeconds.x) gapSeconds.y = gapSeconds.x;
        if (ambientSeconds.y < ambientSeconds.x) ambientSeconds.y = ambientSeconds.x;

        foreach (Entry entry in entries)
        {
            if (entry?.comments == null) continue;
            foreach (string comment in entry.comments)
            {
                if (string.IsNullOrWhiteSpace(comment) || ConsoleFormat.Fits(SamplePrefix, comment, charsPerLine)) continue;
                Debug.LogWarning($"[SO_ConsoleCommentBank] Too long for the console (more than {ConsoleFormat.MaxLines} " +
                                 $"lines of {charsPerLine}): \"{comment}\" ({entry.trigger}). It will be cut with \"…\".", this);
            }
        }
    }
#endif
}
