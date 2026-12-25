using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// The Architect's console window over the taskbar's CONSOLE button: on each comment
/// (<see cref="ConsoleEvents.OnCommentPosted"/>) it grows out of the button, types the comment in
/// after the previous one (dimmed), holds and closes by itself. Never more than
/// <see cref="ConsoleFormat.MaxLines"/> lines: the new comment first, the previous one only in
/// what is left. The player cannot touch it (nothing in it takes raycasts) and it lives on the
/// taskbar's canvas, so it shows over the inventory and hides with the taskbar under other modals.
/// A capture closes it at once.
/// </summary>
public class ConsolePopupView : MonoBehaviour
{
    [SerializeField] private RectTransform window;
    [SerializeField] private TMP_Text body;
    [SerializeField] private RectTransform anchorButton;
    [SerializeField] private SO_ConsoleCommentBank bank;

    [SerializeField, Min(1f)] private float charactersPerSecond = 32f;
    [SerializeField, Min(0f)] private float holdSeconds = 2.5f;
    [SerializeField, Min(0.01f)] private float openSeconds = 0.18f;
    [SerializeField, Min(0.01f)] private float closeSeconds = 0.14f;
    [SerializeField, Min(0.1f)] private float cursorHz = 2f;

    [Tooltip("Alpha of the previous comment (TMP alpha tag, 0..255).")]
    [SerializeField, Range(0, 255)] private int previousAlpha = 110;

    /// <summary>True while the window is on screen (opening, typing, holding or closing).</summary>
    public static bool IsOpen { get; private set; }

    /// <summary>Top edge of the open window, in canvas units from the bottom of the screen.</summary>
    public static float VisibleTop { get; private set; }

    /// <summary>True while a comment is being typed.</summary>
    public static bool IsTyping { get; private set; }

    private enum Phase { Closed, Opening, Typing, Holding, Closing }

    private Phase phase = Phase.Closed;
    private float phaseStart;
    private string previousLines = string.Empty;
    private string currentLines = string.Empty;
    private string previousComment;
    private string previousTime;

    // Render() state: one builder for the whole life of the view, and what it last wrote, so a
    // frame with nothing new to show builds nothing. renderedShown = -1 forces the next write.
    private readonly StringBuilder renderBuilder = new StringBuilder(256);
    private int renderedShown = -1;
    private bool renderedCursorLit;
    private int renderedAlpha = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsOpen = false;
        IsTyping = false;
        VisibleTop = 0f;
    }

    private void Awake()
    {
        ConsoleEvents.OnCommentPosted += HandleComment;
        PlayerEvents.OnPlayerCaptured += HandleCaptured;
        SetScale(0f);
        if (window != null) window.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        ConsoleEvents.OnCommentPosted -= HandleComment;
        PlayerEvents.OnPlayerCaptured -= HandleCaptured;
        IsOpen = IsTyping = false;
    }

    // Switched off while open (the HUD going away): do not leave the subtitle lifted or the button pressed.
    private void OnDisable()
    {
        if (phase != Phase.Closed) Close(true);
    }

    private void HandleCaptured(PlayerStateManager _) => Close(true);

    private void HandleComment(ConsoleComment comment)
    {
        if (window == null || body == null) return;

        int width = bank != null ? bank.CharsPerLine : 48;
        IReadOnlyList<string> fresh = ConsoleFormat.Clamp(ConsoleFormat.Wrap(ConsoleFormat.Prefix(comment.Time), comment.Text, width));

        // The previous comment fills only the lines the new one leaves, its last lines kept.
        var older = new List<string>();
        int room = ConsoleFormat.MaxLines - fresh.Count;
        if (room > 0 && previousComment != null)
        {
            IReadOnlyList<string> before = ConsoleFormat.Wrap(ConsoleFormat.Prefix(previousTime), previousComment, width);
            for (int i = Mathf.Max(0, before.Count - room); i < before.Count; i++) older.Add(before[i]);
        }

        previousLines = older.Count > 0 ? string.Join("\n", older) + "\n" : string.Empty;
        currentLines = string.Join("\n", fresh);
        previousComment = comment.Text;
        previousTime = comment.Time;
        renderedShown = -1;   // new text: the next Render writes it whatever it last showed

        PlaceOverButton();
        window.gameObject.SetActive(true);
        IsOpen = true;
        VisibleTop = window.anchoredPosition.y + window.rect.height;

        // Already up: type the new one straight away.
        Enter(phase == Phase.Closed || phase == Phase.Closing ? Phase.Opening : Phase.Typing);
    }

    private void Update()
    {
        if (phase == Phase.Closed) return;

        float t = Time.unscaledTime - phaseStart;
        switch (phase)
        {
            case Phase.Opening:
                SetScale(Ease(Mathf.Clamp01(t / openSeconds)));
                Render(0);
                if (t >= openSeconds) Enter(Phase.Typing);
                break;

            case Phase.Typing:
                int shown = Mathf.FloorToInt(t * charactersPerSecond);
                Render(shown);
                if (shown >= currentLines.Length) Enter(Phase.Holding);
                break;

            case Phase.Holding:
                Render(currentLines.Length);
                if (t >= holdSeconds) Enter(Phase.Closing);
                break;

            case Phase.Closing:
                SetScale(1f - Ease(Mathf.Clamp01(t / closeSeconds)));
                if (t >= closeSeconds) Close(true);
                break;
        }
    }

    private void Enter(Phase next)
    {
        phase = next;
        phaseStart = Time.unscaledTime;
        IsTyping = next == Phase.Typing;
        if (next == Phase.Typing || next == Phase.Holding) SetScale(1f);
    }

    private void Close(bool immediate)
    {
        if (!immediate) { Enter(Phase.Closing); return; }

        phase = Phase.Closed;
        IsOpen = IsTyping = false;
        SetScale(0f);
        if (window != null) window.gameObject.SetActive(false);
    }

    /// <summary>The previous comment dimmed, then the new one up to <paramref name="shown"/>
    /// characters, then a blinking cursor.</summary>
    private void Render(int shown)
    {
        shown = Mathf.Clamp(shown, 0, currentLines.Length);
        bool cursorLit = Mathf.Repeat(Time.unscaledTime * cursorHz, 1f) < 0.5f;

        // Called every frame while open, but the text only changes when another character is typed
        // or the cursor blinks: nothing is built (no garbage) on the frames in between.
        if (shown == renderedShown && cursorLit == renderedCursorLit && previousAlpha == renderedAlpha) return;
        renderedShown = shown;
        renderedCursorLit = cursorLit;
        renderedAlpha = previousAlpha;

        StringBuilder text = renderBuilder;
        text.Clear();
        if (previousLines.Length > 0) text.Append("<alpha=#").Append(previousAlpha.ToString("X2")).Append('>')
                                          .Append(previousLines).Append("<alpha=#FF>");
        text.Append(currentLines, 0, shown);

        if (cursorLit) text.Append('_');

        string value = text.ToString();
        if (body.text != value) body.text = value;
    }

    /// <summary>Puts the window's bottom-left corner on the CONSOLE button's top-left corner.</summary>
    private void PlaceOverButton()
    {
        if (anchorButton == null || window.parent == null) return;

        var corners = new Vector3[4];
        anchorButton.GetWorldCorners(corners);
        var parent = (RectTransform)window.parent;
        Vector2 local = parent.InverseTransformPoint(corners[1]);
        Vector2 fromBottomLeft = local - parent.rect.min;
        window.anchoredPosition = new Vector2(fromBottomLeft.x, fromBottomLeft.y + 12f);
    }

    private void SetScale(float s)
    {
        if (window != null) window.localScale = new Vector3(Mathf.Max(s, 0.0001f), Mathf.Max(s, 0.0001f), 1f);
    }

    private static float Ease(float t) => 1f - (1f - t) * (1f - t) * (1f - t);
}
