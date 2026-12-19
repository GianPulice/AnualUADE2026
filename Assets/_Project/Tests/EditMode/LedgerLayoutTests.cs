using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

/// <summary>
/// The ledger's rows: one block per discovered zone, inside it one group per category (keys,
/// components, essential, notes; empty ones left out), items in alphabetical order, numbered from 1
/// in each zone.
/// </summary>
public class LedgerLayoutTests
{
    private static LedgerItem Item(string id, string name, int category, bool retrieved = false, float? seconds = null) =>
        new LedgerItem(id, name, category, retrieved, seconds);

    private static LedgerZone Zone(string id, string title, params LedgerItem[] items) =>
        new LedgerZone(id, title, items);

    private static List<LedgerRow> ItemRows(List<LedgerRow> rows, string zoneId) =>
        rows.Where(r => r.Kind == LedgerRowKind.Item && r.ZoneId == zoneId).ToList();

    [Test]
    public void Build_SortsAlphabeticallyInsideCategory()
    {
        var rows = LedgerLayout.Build(new[]
        {
            Zone("ZONE_01", "THE FACTORY",
                 Item("c", "NUCLEO_MECANICO", 2), Item("a", "FUSIBLE_NUEVO", 2), Item("b", "nucleo_energetico", 2)),
        });

        CollectionAssert.AreEqual(new[] { "FUSIBLE_NUEVO", "nucleo_energetico", "NUCLEO_MECANICO" },
                                  ItemRows(rows, "ZONE_01").Select(r => r.Text).ToArray());
    }

    [Test]
    public void Build_NumbersRestartPerZone()
    {
        var rows = LedgerLayout.Build(new[]
        {
            Zone("ZONE_01", "THE FACTORY", Item("a", "A", 0), Item("b", "B", 1), Item("c", "C", 3)),
            Zone("ZONE_02", "THE BASEMENT", Item("d", "D", 1), Item("e", "E", 1)),
        });

        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, ItemRows(rows, "ZONE_01").Select(r => r.Number).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2 }, ItemRows(rows, "ZONE_02").Select(r => r.Number).ToArray());
    }

    [Test]
    public void Build_SkipsEmptyCategories()
    {
        var rows = LedgerLayout.Build(new[] { Zone("ZONE_01", "THE FACTORY", Item("a", "A", 0), Item("n", "N", 3)) });

        CollectionAssert.AreEqual(new[] { 0, 3 },
                                  rows.Where(r => r.Kind == LedgerRowKind.CategoryHeader).Select(r => r.Category).ToArray());
    }

    [Test]
    public void Build_ZoneHeaderCountsRetrieved()
    {
        var rows = LedgerLayout.Build(new[]
        {
            Zone("ZONE_01", "THE FACTORY", Item("a", "A", 0), Item("b", "B", 1), Item("c", "C", 1), Item("d", "D", 3)),
            Zone("ZONE_02", "THE BASEMENT", Item("e", "E", 0, true, 10f), Item("f", "F", 1, true, 20f)),
        });

        LedgerRow[] headers = rows.Where(r => r.Kind == LedgerRowKind.ZoneHeader).ToArray();
        Assert.AreEqual(2, headers.Length);
        Assert.AreEqual(0, headers[0].RetrievedCount);
        Assert.AreEqual(4, headers[0].Total);
        Assert.AreEqual(2, headers[1].RetrievedCount);
        Assert.AreEqual(2, headers[1].Total);
        Assert.AreEqual("THE FACTORY", headers[0].Text);
    }

    [Test]
    public void Build_TieOnNameBreaksById()
    {
        var rows = LedgerLayout.Build(new[]
        {
            Zone("ZONE_01", "THE FACTORY",
                 Item("nota_valvulas_right", "Valve Note", 3), Item("nota_valvulas_left", "Valve Note", 3)),
        });

        CollectionAssert.AreEqual(new[] { "nota_valvulas_left", "nota_valvulas_right" },
                                  ItemRows(rows, "ZONE_01").Select(r => r.ItemId).ToArray());
    }

    [Test]
    public void Build_CategoryOrderIsKeysComponentsEssentialNotes()
    {
        var rows = LedgerLayout.Build(new[]
        {
            Zone("ZONE_01", "THE FACTORY", Item("n", "A_NOTE", 3), Item("s", "A_CORE", 2), Item("c", "A_PART", 1), Item("k", "Z_KEY", 0)),
        });

        CollectionAssert.AreEqual(new[] { "Z_KEY", "A_PART", "A_CORE", "A_NOTE" },
                                  ItemRows(rows, "ZONE_01").Select(r => r.Text).ToArray());
    }

    [Test]
    public void Build_RowsCarryRetrievedStateAndTime()
    {
        var rows = LedgerLayout.Build(new[] { Zone("ZONE_01", "THE FACTORY", Item("a", "A", 0, true, 125f), Item("b", "B", 0)) });

        List<LedgerRow> items = ItemRows(rows, "ZONE_01");
        Assert.IsTrue(items[0].Retrieved);
        Assert.AreEqual(125f, items[0].Seconds);
        Assert.IsFalse(items[1].Retrieved);
        Assert.IsNull(items[1].Seconds);
    }

    [Test]
    public void Build_OrderIsZoneHeaderThenCategoryHeaderThenItems()
    {
        var rows = LedgerLayout.Build(new[] { Zone("ZONE_01", "THE FACTORY", Item("a", "A", 0)) });

        CollectionAssert.AreEqual(new[] { LedgerRowKind.ZoneHeader, LedgerRowKind.CategoryHeader, LedgerRowKind.Item },
                                  rows.Select(r => r.Kind).ToArray());
    }
}
