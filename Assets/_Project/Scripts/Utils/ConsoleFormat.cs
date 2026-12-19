using System.Collections.Generic;
using System.Text;

/// <summary>
/// The look of an Architect comment in the console, pure so it can be tested: "HH:MM > " then the
/// text, wrapped on words to the window's width with the continuation lines indented under the
/// text, never more than <see cref="MaxLines"/>. The designer writes plain text; this adds the rest.
/// </summary>
public static class ConsoleFormat
{
    public const int MaxLines = 3;
    public const string Ellipsis = "…";

    public static string Prefix(string clockHHMM) => $"{clockHHMM} > ";

    /// <summary>
    /// <paramref name="text"/> after <paramref name="prefix"/>, cut into lines of at most
    /// <paramref name="charsPerLine"/> characters on word boundaries. Lines after the first start
    /// with spaces as wide as the prefix. A word longer than a line is cut.
    /// </summary>
    public static IReadOnlyList<string> Wrap(string prefix, string text, int charsPerLine)
    {
        prefix ??= string.Empty;
        string indent = new string(' ', prefix.Length);
        int room = charsPerLine - prefix.Length;
        if (room < 1) room = 1;

        var lines = new List<string>();
        var current = new StringBuilder();
        string[] words = (text ?? string.Empty).Trim().Split(new[] { ' ', '\n', '\r', '\t' },
                                                               System.StringSplitOptions.RemoveEmptyEntries);

        void Flush()
        {
            lines.Add((lines.Count == 0 ? prefix : indent) + current);
            current.Clear();
        }

        foreach (string raw in words)
        {
            string word = raw;
            while (word.Length > room)
            {
                if (current.Length > 0) Flush();
                current.Append(word, 0, room);
                Flush();
                word = word.Substring(room);
            }

            int needed = current.Length == 0 ? word.Length : current.Length + 1 + word.Length;
            if (needed > room) Flush();
            if (current.Length > 0) current.Append(' ');
            current.Append(word);
        }

        if (current.Length > 0 || lines.Count == 0) Flush();
        return lines;
    }

    public static bool Fits(string prefix, string text, int charsPerLine) =>
        Wrap(prefix, text, charsPerLine).Count <= MaxLines;

    /// <summary>At most <see cref="MaxLines"/>; when it had more, the last kept line ends in "…".</summary>
    public static IReadOnlyList<string> Clamp(IReadOnlyList<string> lines)
    {
        if (lines == null || lines.Count <= MaxLines) return lines;

        var kept = new List<string>(MaxLines);
        for (int i = 0; i < MaxLines; i++) kept.Add(lines[i]);
        kept[MaxLines - 1] = kept[MaxLines - 1].TrimEnd() + Ellipsis;
        return kept;
    }
}
