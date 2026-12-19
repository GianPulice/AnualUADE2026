/// <summary>
/// LEDGER.EXE's fixed-width columns, pure so they can be tested: the STATUS · TIME column of an item
/// row and the count of a zone header. The time is the Architect's clock (seconds of the day,
/// <c>TaskbarClock.NowSeconds</c>) as "HH:MM".
/// </summary>
public static class LedgerText
{
    public const int StatusWidth = 15; // "RETRIEVED 02:14"

    public static string Status(bool retrieved, bool isNew, float? clockSeconds)
    {
        string word = !retrieved ? "AWAITING" : isNew ? "NEW" : "RETRIEVED";
        string time = retrieved && clockSeconds.HasValue ? TaskbarText.Clock(0f, clockSeconds.Value) : "--:--";
        return word.PadRight(StatusWidth - 6) + " " + time;
    }

    public static string Count(int retrieved, int total) => retrieved.ToString("00") + "/" + total.ToString("00");
}
