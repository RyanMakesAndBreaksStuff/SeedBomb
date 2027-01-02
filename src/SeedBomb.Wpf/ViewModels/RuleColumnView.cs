using System.Collections.ObjectModel;
using System.ComponentModel;

namespace SeedBomb.ViewModels;

/// <summary>Header row of one column group in <see cref="RuleColumnView.Rows"/>.</summary>
/// <param name="Name">Group name; also the collapsed-state key.</param>
/// <param name="ItemCount">Items in the group after filtering, whether or not it is expanded.</param>
/// <param name="IsExpanded">False when the group's items are hidden.</param>
public sealed record ColumnGroupHeader(string Name, int ItemCount, bool IsExpanded)
{
    /// <summary>Header text, e.g. "Mapped (3)".</summary>
    public string Label => $"{Name} ({ItemCount})";
}

/// <summary>One filtered, sorted group.</summary>
/// <param name="Name">Group name.</param>
/// <param name="Items">Items sorted by display name.</param>
public sealed record ColumnGroup(string Name, IReadOnlyList<PickerColumn> Items)
{
    /// <summary>Number of items after filtering.</summary>
    public int ItemCount => Items.Count;
}

/// <summary>
/// Grouped, filtered, collapsible view over the rule editor's columns. <see cref="Rows"/> is flat
/// (header, items, header, items) so a single virtualizing list can show it.
/// </summary>
public sealed class RuleColumnView : INotifyPropertyChanged
{
    private readonly IReadOnlyList<PickerColumn> _source;
    private readonly Func<PickerColumn, bool> _matches;
    private readonly HashSet<string> _collapsed;

    /// <summary>Creates the view and builds it once.</summary>
    /// <param name="source">Live column list; re-read on every <see cref="Refresh"/>.</param>
    /// <param name="matches">Search and chip filter; re-evaluated on every <see cref="Refresh"/>.</param>
    /// <param name="collapsed">Collapsed group names, owned by the caller so they outlive this view. Null starts with every group expanded.</param>
    public RuleColumnView(
        IReadOnlyList<PickerColumn> source, Func<PickerColumn, bool> matches, HashSet<string>? collapsed = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(matches);
        _source = source;
        _matches = matches;
        _collapsed = collapsed ?? new(StringComparer.Ordinal);
        Refresh();
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Non-empty groups in group order.</summary>
    public IReadOnlyList<ColumnGroup> Groups { get; private set; } = [];

    /// <summary>Flat rows: a <see cref="ColumnGroupHeader"/> then that group's <see cref="PickerColumn"/> rows.</summary>
    public ObservableCollection<object> Rows { get; } = [];

    /// <summary>True when no column passes the filter.</summary>
    public bool IsEmpty => Groups.Count == 0;

    /// <summary>Rebuilds groups and rows from the source list and the current filter.</summary>
    public void Refresh()
    {
        Groups =
        [
            .. _source.Where(_matches)
                .GroupBy(c => (c.GroupOrder, c.GroupName))
                .OrderBy(g => g.Key.GroupOrder)
                .Select(g => new ColumnGroup(
                    g.Key.GroupName,
                    [.. g.OrderBy(c => c.DisplayName, StringComparer.CurrentCulture)])),
        ];

        Rows.Clear();
        foreach (var group in Groups)
        {
            var expanded = !_collapsed.Contains(group.Name);
            Rows.Add(new ColumnGroupHeader(group.Name, group.ItemCount, expanded));
            if (!expanded)
                continue;
            foreach (var column in group.Items)
                Rows.Add(column);
        }

        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Groups)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEmpty)));
    }

    /// <summary>Collapses or expands the group named <paramref name="groupName"/>.</summary>
    public void Toggle(string groupName)
    {
        if (!_collapsed.Remove(groupName))
            _collapsed.Add(groupName);
        Refresh();
    }
}
