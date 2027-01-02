using SeedBomb.ViewModels;
using Xunit;

namespace SeedBomb.Wpf.Tests;

public class RuleColumnViewTests
{
    private static PickerColumn Col(string name, string group, int order, bool selectable = true) =>
        new(name.ToLowerInvariant(), name, "Text", selectable, selectable ? null : "reason")
        { GroupName = group, GroupOrder = order, StateKey = group };

    private static readonly PickerColumn[] Columns =
    [
        Col("Zulu", "Unmapped", 2), Col("Alpha", "Unmapped", 2),
        Col("Mike", "Mapped", 0), Col("Delta", "Disabled", 3, selectable: false),
        Col("Echo", "Unmapped · required", 1),
    ];

    private static RuleColumnView View(Func<PickerColumn, bool>? matches = null) =>
        new(Columns, c => matches?.Invoke(c) ?? true);

    [Fact]
    public void Groups_follow_group_order_and_items_sort_by_display_name()
    {
        var view = View();
        Assert.Equal(["Mapped", "Unmapped · required", "Unmapped", "Disabled"], view.Groups.Select(g => g.Name));
        Assert.Equal(["Alpha", "Zulu"], view.Groups[2].Items.Select(c => c.DisplayName));
    }

    [Fact]
    public void Rows_interleave_headers_and_items()
    {
        var rows = View().Rows;
        Assert.Equal(9, rows.Count);
        Assert.IsType<ColumnGroupHeader>(rows[0]);
        Assert.Equal("Mike", Assert.IsType<PickerColumn>(rows[1]).DisplayName);
        Assert.Equal("Unmapped (2)", Assert.IsType<ColumnGroupHeader>(rows[4]).Label);
    }

    [Fact]
    public void Filter_drops_items_and_empty_groups_and_counts_are_post_filter()
    {
        var view = View(c => c.DisplayName is "Alpha" or "Mike");
        Assert.Equal(["Mapped", "Unmapped"], view.Groups.Select(g => g.Name));
        Assert.Equal(1, view.Groups[1].ItemCount);
        Assert.False(view.IsEmpty);
    }

    [Fact]
    public void IsEmpty_when_nothing_matches()
    {
        var view = View(_ => false);
        Assert.True(view.IsEmpty);
        Assert.Empty(view.Rows);
    }

    [Fact]
    public void Collapsing_removes_only_that_groups_items_and_keeps_its_header()
    {
        var view = View();
        view.Toggle("Unmapped");
        Assert.Equal(7, view.Rows.Count);
        var header = view.Rows.OfType<ColumnGroupHeader>().Single(h => h.Name == "Unmapped");
        Assert.False(header.IsExpanded);
        Assert.Equal(2, header.ItemCount);
        Assert.DoesNotContain(view.Rows.OfType<PickerColumn>(), c => c.GroupName == "Unmapped");
    }

    [Fact]
    public void Collapsed_state_survives_refresh_and_expands_again_on_second_toggle()
    {
        var view = View();
        view.Toggle("Disabled");
        view.Refresh();
        Assert.False(view.Rows.OfType<ColumnGroupHeader>().Single(h => h.Name == "Disabled").IsExpanded);
        Assert.True(view.Rows.OfType<ColumnGroupHeader>().Single(h => h.Name == "Unmapped").IsExpanded);
        view.Toggle("Disabled");
        Assert.Equal(9, view.Rows.Count);
    }

    [Fact]
    public void Refresh_re_reads_the_source_list_and_the_filter()
    {
        var source = Columns.ToList();
        var keep = true;
        var view = new RuleColumnView(source, _ => keep);
        source.Add(Col("Bravo", "Mapped", 0));
        view.Refresh();
        Assert.Equal(["Bravo", "Mike"], view.Groups[0].Items.Select(c => c.DisplayName));
        keep = false;
        view.Refresh();
        Assert.True(view.IsEmpty);
    }

    [Fact]
    public void Five_thousand_columns_refresh_in_under_50_ms()
    {
        var source = Enumerable.Range(0, 5000)
            .Select(i => Col($"Column {i:D4}", i % 2 == 0 ? "Mapped" : "Unmapped", i % 2 == 0 ? 0 : 2)).ToList();
        var view = new RuleColumnView(source, _ => true);
        for (var i = 0; i < 5; i++) view.Refresh();
        var samples = new List<double>();
        for (var i = 0; i < 20; i++)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            view.Refresh();
            samples.Add(sw.Elapsed.TotalMilliseconds);
        }
        samples.Sort();
        Assert.True(samples[18] < 50, $"p95 was {samples[18]:F1} ms");
    }
}