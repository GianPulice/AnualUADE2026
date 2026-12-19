using System.Collections.Generic;
using NUnit.Framework;

/// <summary>
/// How an Architect comment is laid out in the console window: "HH:MM > " then the text, wrapped on
/// words with the continuation lines indented under the text, never more than three lines.
/// </summary>
public class ConsoleFormatTests
{
    [Test]
    public void Prefix_IsClockAndPrompt() => Assert.AreEqual("02:14 > ", ConsoleFormat.Prefix("02:14"));

    [Test]
    public void Wrap_ShortText_OneLine()
    {
        IReadOnlyList<string> lines = ConsoleFormat.Wrap("02:14 > ", "run.", 40);
        Assert.AreEqual(1, lines.Count);
        Assert.AreEqual("02:14 > run.", lines[0]);
    }

    [Test]
    public void Wrap_BreaksOnWords_IndentsContinuation()
    {
        IReadOnlyList<string> lines = ConsoleFormat.Wrap("02:14 > ", "three minutes left. how can he be so stupid, honestly.", 40);
        Assert.AreEqual(2, lines.Count);
        Assert.AreEqual("02:14 > three minutes left. how can he", lines[0]);
        Assert.AreEqual("        be so stupid, honestly.", lines[1]);
        foreach (string line in lines) Assert.LessOrEqual(line.Length, 40);
    }

    [Test]
    public void Wrap_LongWord_IsCut()
    {
        IReadOnlyList<string> lines = ConsoleFormat.Wrap("> ", new string('a', 25), 10);
        foreach (string line in lines) Assert.LessOrEqual(line.Length, 10);
        Assert.AreEqual(25, string.Concat(lines).Replace(">", "").Replace(" ", "").Length);
    }

    [Test]
    public void Fits_FourLines_False()
    {
        string text = "one two three four five six seven eight nine ten eleven twelve thirteen fourteen";
        Assert.IsFalse(ConsoleFormat.Fits("02:14 > ", text, 20));
        Assert.IsTrue(ConsoleFormat.Fits("02:14 > ", "run.", 20));
    }

    [Test]
    public void Clamp_FourLines_KeepsThreeWithEllipsis()
    {
        IReadOnlyList<string> clamped = ConsoleFormat.Clamp(new[] { "a b", "c d", "e f", "g h" });
        Assert.AreEqual(3, clamped.Count);
        Assert.AreEqual("e f…", clamped[2]);
    }

    [Test]
    public void Clamp_ThreeLines_Unchanged()
    {
        IReadOnlyList<string> clamped = ConsoleFormat.Clamp(new[] { "a", "b", "c" });
        CollectionAssert.AreEqual(new[] { "a", "b", "c" }, clamped);
    }
}
