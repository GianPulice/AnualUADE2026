using System;
using System.Collections.Generic;

/// <summary>One object the Architect placed in a zone, as the ledger shows it.</summary>
public readonly struct LedgerItem
{
    public readonly string Id;
    public readonly string Name;
    /// <summary>Group order: 0 KEYS, 1 COMPONENTS, 2 ESSENTIAL, 3 NOTES.</summary>
    public readonly int Category;
    public readonly bool Retrieved;
    /// <summary>Seconds into the level when it was first picked up; null while AWAITING.</summary>
    public readonly float? Seconds;

    public LedgerItem(string id, string name, int category, bool retrieved, float? seconds)
    {
        Id = id ?? string.Empty;
        Name = name ?? string.Empty;
        Category = category;
        Retrieved = retrieved;
        Seconds = seconds;
    }
}

/// <summary>A discovered zone and everything placed in it.</summary>
public readonly struct LedgerZone
{
    public readonly string Id;
    public readonly string Title;
    public readonly IReadOnlyList<LedgerItem> Items;

    public LedgerZone(string id, string title, IReadOnlyList<LedgerItem> items)
    {
        Id = id ?? string.Empty;
        Title = title ?? string.Empty;
        Items = items ?? Array.Empty<LedgerItem>();
    }
}

public enum LedgerRowKind { ZoneHeader, CategoryHeader, Item }

/// <summary>One line of the ledger list. Which fields mean something depends on <see cref="Kind"/>.</summary>
public readonly struct LedgerRow
{
    public readonly LedgerRowKind Kind;
    public readonly string ZoneId;
    /// <summary>Zone title (ZoneHeader) or item name (Item); empty for CategoryHeader.</summary>
    public readonly string Text;
    public readonly int Category;
    /// <summary>Item number inside its zone, from 1.</summary>
    public readonly int Number;
    public readonly string ItemId;
    public readonly bool Retrieved;
    public readonly float? Seconds;
    /// <summary>ZoneHeader only.</summary>
    public readonly int RetrievedCount;
    /// <summary>ZoneHeader only.</summary>
    public readonly int Total;

    public LedgerRow(LedgerRowKind kind, string zoneId, string text, int category, int number, string itemId,
                     bool retrieved, float? seconds, int retrievedCount, int total)
    {
        Kind = kind;
        ZoneId = zoneId;
        Text = text;
        Category = category;
        Number = number;
        ItemId = itemId;
        Retrieved = retrieved;
        Seconds = seconds;
        RetrievedCount = retrievedCount;
        Total = total;
    }
}

/// <summary>
/// The rows of LEDGER.EXE, pure so it can be tested: zones in the order given, each with a header
/// counting what was retrieved; inside, one group per category in ascending order (empty ones left
/// out); inside a group, alphabetical by name (ignoring case), ties broken by ID. Numbering starts at
/// 1 in every zone and runs on across its groups.
/// </summary>
public static class LedgerLayout
{
    private static int Compare(LedgerItem a, LedgerItem b)
    {
        int byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        return byName != 0 ? byName : string.CompareOrdinal(a.Id, b.Id);
    }

    public static List<LedgerRow> Build(IReadOnlyList<LedgerZone> discoveredZones)
    {
        var rows = new List<LedgerRow>();
        if (discoveredZones == null) return rows;

        foreach (LedgerZone zone in discoveredZones)
        {
            var items = new List<LedgerItem>(zone.Items);
            int retrieved = 0;
            foreach (LedgerItem item in items) if (item.Retrieved) retrieved++;

            rows.Add(new LedgerRow(LedgerRowKind.ZoneHeader, zone.Id, zone.Title, -1, 0, null, false, null,
                                   retrieved, items.Count));

            items.Sort((a, b) => a.Category != b.Category ? a.Category.CompareTo(b.Category) : Compare(a, b));

            int number = 0;
            int category = int.MinValue;
            foreach (LedgerItem item in items)
            {
                if (item.Category != category)
                {
                    category = item.Category;
                    rows.Add(new LedgerRow(LedgerRowKind.CategoryHeader, zone.Id, string.Empty, category, 0, null,
                                           false, null, 0, 0));
                }

                rows.Add(new LedgerRow(LedgerRowKind.Item, zone.Id, item.Name, item.Category, ++number, item.Id,
                                       item.Retrieved, item.Seconds, 0, 0));
            }
        }

        return rows;
    }
}
