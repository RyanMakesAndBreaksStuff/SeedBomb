### Task P1-5: `RuleColumnCatalog` builds its own grouped, collapsible list with no `ICollectionView`

**Authors:** tests (Step 1), csharp (Step 3). Commands and rules: see `migration/MIGRATION.md`. Needs decision D-1.

**Owns:** `RuleColumnView`, `ColumnGroupHeader`, `ColumnGroup`, `IsColumnGroupHeaderConverter`, the grouping, sort and filter rules, and collapsed-group state (moved from code-behind into `RuleColumnCatalog`, which passes it to each view it creates). Public surface change approved here: `RuleColumnCatalog.ColumnsView` and `RuleEditorViewModel.ColumnsView` change type from `ICollectionView?` to `RuleColumnView?`.

**Files:**

- Create: `src/SeedBomb.Wpf/ViewModels/RuleColumnView.cs` — the grouped list (moves to App in P1-8)
- Modify: `src/SeedBomb.Wpf/ViewModels/RuleColumnCatalog.cs:5, 15, 20-21, 96-127`
- Create: `src/SeedBomb.Wpf/Converters/IsColumnGroupHeaderConverter.cs` — true when the bound row is a `ColumnGroupHeader`
- Modify: `src/SeedBomb.Wpf/Resources/Shared.xaml:16` — register the converter as `IsColumnGroupHeaderConverter`, beside the others
- Modify: `src/SeedBomb.Wpf/ViewModels/RuleEditorViewModel.cs:217, 233, 238-240, 711-712, 741-742, 754-755, 1013`
- Modify: `src/SeedBomb.Wpf/Views/Controls/RuleColumnListControl.xaml:51-165`, `RuleColumnListControl.xaml.cs:11-37`
- Modify: `src/SeedBomb.Wpf.Tests/RuleColumnCatalogTests.cs:13-69`, `Views/RulesPageStaTests.cs:207-226, 609-618, 649-651` (plus three new tests)
- Create: `src/SeedBomb.Wpf.Tests/RuleColumnViewTests.cs`
- Signal: `src/SeedBomb.Wpf.Tests/RuleColumnViewTests.cs`

**Shape.** One flat list feeds one virtualizing `ListBox`: a `ColumnGroupHeader` row, then that group's `PickerColumn` rows, repeated. Collapsing a group removes its item rows from the flat list. Nested `ItemsControl`s or `Expander`s are not allowed: they lose virtualization.

- [ ] **Step 1: Establish the observable pre-change signal**

`src/SeedBomb.Wpf.Tests/RuleColumnViewTests.cs` (plain `[Fact]`, no STA: the view has no WPF dependency):

```csharp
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
```

`Five_thousand_columns_refresh_in_under_50_ms` measures the view rebuild only, not bound-list UI cost, since nothing subscribes to the collection.

Add to `src/SeedBomb.Wpf.Tests/Views/RulesPageStaTests.cs`, after `ColumnGroups_CollapseOnHeaderClick_AndStayCollapsedAcrossRefresh`. These are STA tests because only the real `ListBox` writes `null` back through the two-way `SelectedItem` binding when `Rows` is cleared:

```csharp
    [StaFact]
    public void SearchChange_KeepsSelectedColumnAndUnsavedDraft()
    {
        var (_, vm) = LoadRulesPageForProfileOnSta();
        var selected = SelectNameAndEditDraft(vm);

        vm.SearchText = "na";
        Flush();

        Assert.Equal(selected, vm.SelectedColumn);
        Assert.Equal("unsaved", vm.ConstantText);
        Assert.Empty(CapturedBindingErrors);
    }

    [StaFact]
    public void ChipChange_KeepsSelectedColumnAndUnsavedDraft()
    {
        var (_, vm) = LoadRulesPageForProfileOnSta(nameRequired: true);
        var selected = SelectNameAndEditDraft(vm);

        vm.SetColumnFilterModeCommand.Execute(vm.ColumnFilterModes.Single(m => m.Key == "Required"));
        Flush();

        Assert.Equal(selected, vm.SelectedColumn);
        Assert.Equal("unsaved", vm.ConstantText);
        Assert.Empty(CapturedBindingErrors);
    }

    [StaFact]
    public void CollapsingTheSelectedGroup_KeepsSelectedColumnAndUnsavedDraft()
    {
        var (page, vm) = LoadRulesPageForProfileOnSta();
        var selected = SelectNameAndEditDraft(vm);
        var list = FindVisualChildren<ListBox>(page).Single(l => l.Items.OfType<ColumnGroupHeader>().Any());

        InvokeClick(GroupHeader(page, "Unmapped"));
        Flush();
        Assert.DoesNotContain(selected, list.Items.Cast<object>());
        Assert.Equal(selected, vm.SelectedColumn);
        Assert.Equal("unsaved", vm.ConstantText);

        InvokeClick(GroupHeader(page, "Unmapped"));
        Flush();
        Assert.Equal(selected, list.SelectedItem); // the highlight comes back with the row
        Assert.Equal("unsaved", vm.ConstantText);
        Assert.Empty(CapturedBindingErrors);
    }

    private static PickerColumn SelectNameAndEditDraft(RuleEditorViewModel vm)
    {
        var column = vm.SettableColumns.Single(c => c.LogicalName == "name");
        vm.SelectedColumn = column;
        vm.SelectedOp = "constant";
        vm.ConstantText = "unsaved";
        Flush();
        return column;
    }
```

`LoadRulesPageForProfileOnSta` (`:609`) gains an optional `bool nameRequired = false`; when true it sets `name.RequiredLevel = new AttributeRequiredLevelManagedProperty(AttributeRequiredLevel.ApplicationRequired)`, so the column passes the Required chip.

- [ ] **Step 2: Capture the current signal**

Run: `dotnet build src/SeedBomb.Wpf.Tests/SeedBomb.Wpf.Tests.csproj -c Release`

Expected: fails with `error CS0246` for `RuleColumnView` and `ColumnGroupHeader`.

- [ ] **Step 3: Implement the minimum fix**

`src/SeedBomb.Wpf/ViewModels/RuleColumnView.cs`:

```csharp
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
```

`RuleColumnCatalog.cs`:

```csharp
    // :5 — delete `using System.Windows.Data;`. `using System.ComponentModel;` goes too if unused.

    // beside _filterKey (:15)
    // Owned here, not by the view: BindView creates a new view on every metadata load or retry.
    private readonly HashSet<string> _collapsedGroups = new(StringComparer.Ordinal);

    // :20-21
    /// <summary>Grouped view. Null until a profile-driven metadata load binds it.</summary>
    public RuleColumnView? ColumnsView { get; private set; }

    // :104-110
    /// <summary>Creates <see cref="ColumnsView"/> over the current column list (profile path only).</summary>
    public void BindView(Predicate<PickerColumn> matches)
    {
        ArgumentNullException.ThrowIfNull(matches);
        ColumnsView = new RuleColumnView(_allColumns, c => matches(c), _collapsedGroups);
    }

    // :112-127
    /// <summary>Rebuilds the grouped view after the column list or the filter changed.</summary>
    public void ApplyGrouping() => ColumnsView?.Refresh();
```

`Clear()` still sets `ColumnsView = null` and leaves `_collapsedGroups` alone. `RuleEditorViewModel.cs:217` becomes `public RuleColumnView? ColumnsView => _catalog.ColumnsView;`. The `_catalog.ApplyGrouping()` calls just before `:742` and `:755` become redundant and are deleted.

`Rows.Clear()` makes the bound `ListBox` write `null` into `SelectedColumn`, and `OnSelectedColumnChanged` (`:238-240`) would then discard the unsaved rule draft. So every rebuild goes through one helper, `RebuildRows`:

- `:233, :742, :755, :1013`: `ColumnsView?.Refresh();` becomes `RebuildRows(() => ColumnsView?.Refresh());`.
- `:711-712` (a metadata load or retry binds a new view, so the list gets a new `Rows`): `RebuildRows(() => { _catalog.BindView(MatchesColumnFilter); OnPropertyChanged(nameof(ColumnsView)); });`.
- The lines after them that set `SelectedColumn` (`:716, :744, :1014`) stay as written. They run with the flag clear, so a column whose mapped state flipped still reloads its committed rule.
- `OnSelectedColumnChanged` starts with `if (_rebuildingRows) return;`.

The selection is kept while its column passes the search and chip filter, including when the column sits inside a collapsed group: collapsing hides the row but must not lose the draft. Only a column that is filtered out is deselected, which loads the blank draft as today (after a metadata load or a rule save or delete, `:716` and `:1014` then select it again by name, as today). Add to `RuleEditorViewModel`:

```csharp
    /// <summary>Collapses or expands a column group without losing the selected column.</summary>
    [RelayCommand]
    private void ToggleColumnGroup(string groupName)
    {
        RebuildRows(() => ColumnsView?.Toggle(groupName));
    }

    private bool _rebuildingRows;

    // The bound list writes null into SelectedColumn when its rows are cleared. Keep the selection
    // and the unsaved draft unless the column no longer passes the filter.
    private void RebuildRows(Action rebuild)
    {
        var selected = SelectedColumn;
        _rebuildingRows = true;
        try
        {
            rebuild();
            SelectedColumn = null; // forces a change, so the list highlights a row that just reappeared
            SelectedColumn = selected;
        }
        finally
        {
            _rebuildingRows = false;
        }

        // Groups, not Rows: a column inside a collapsed group is still present. By name, because
        // ResetFromMetadata rebuilds the records.
        if (selected is not null && ColumnsView is { } view
            && !view.Groups.Any(g => g.Items.Any(c => c.LogicalName == selected.LogicalName)))
            SelectedColumn = null;
    }
```

**XAML** (`RuleColumnListControl.xaml`), behaviour to keep exactly:

- Empty text: the `DataTrigger` at `:58` binds `ColumnsView.IsEmpty, TargetNullValue=True` (unchanged path; the type now provides `IsEmpty`).
- `ListBox ItemsSource="{Binding ColumnsView.Rows}"`; delete `<ListBox.GroupStyle>` (`:78-127`), the comment above it (`:76-77`) and `VirtualizingPanel.IsVirtualizingWhenGrouping`. Keep `IsVirtualizing="True"`, `VirtualizationMode="Recycling"`, `ScrollUnit="Pixel"`.
- Two implicit `DataTemplate`s in `ListBox.Resources`: `DataType="{x:Type vm:PickerColumn}"` takes the existing item template (`:167-227`) unchanged; `DataType="{x:Type vm:ColumnGroupHeader}"` is a `ToggleButton` (today `:86-113`) with the existing header template (`:92-112`: chevron `ChevronDown16` expanded, `ChevronRight16` collapsed, `DG.GroupLabel` text), `IsChecked="{Binding IsExpanded, Mode=OneWay}"`, text `{Binding Label}`, `AutomationProperties.Name="{Binding Name}"`, `Command="{Binding DataContext.ToggleColumnGroupCommand, RelativeSource={RelativeSource AncestorType=Page}}"`, `CommandParameter="{Binding Name}"`.
- `ItemContainerStyle`: keep the existing setters and template. Add a `DataTrigger` on the item being a header (bind `{Binding}` through the new `IsColumnGroupHeaderConverter`) that sets `Focusable=False`, removes the hover and selected visuals, and sets `IsEnabled=True` and `ToolTip={x:Null}`. Both setters are required: the existing `IsSelectable` and `DisabledReason` bindings (`:135-136`) have no such property on a header, and `RulesPageStaTests` asserts that no binding error is captured. A header must never become `SelectedItem`. Phase 2 must re-create the header guard in the Avalonia item container setup (Avalonia has no `DataTrigger` or container style selector).
- `RuleColumnListControl.xaml.cs`: delete `_collapsedGroups` and the four header handlers (`:11-37`).

**Mechanical test edits** (D-1, D-8). Ryan reads the before and after text of `RuleColumnCatalogTests.cs:48-50` before the commit (D-8):

- `RuleColumnCatalogTests.cs:13-69`: `catalog.ColumnsView!.Groups!.Cast<CollectionViewGroup>()` becomes `catalog.ColumnsView!.Groups`; `(string)g.Name` becomes `g.Name`; `group.Items.Cast<PickerColumn>()` becomes `group.Items`; top-level enumeration of the view becomes `ColumnsView.Rows.OfType<PickerColumn>()`. Expected group names and item orders unchanged. Drop `[Collection("StaUi")]` and change `StaFact` to `Fact` on this class only.
- `RulesPageStaTests.cs:649-651` (`GroupHeader`): find the `ToggleButton` whose `DataContext is ColumnGroupHeader { Name: var n }` with that name.
- `RulesPageStaTests.cs:207-226`: `FindAncestor<GroupItem>(header)` no longer exists. "Group has visible items" becomes `vm.ColumnsView!.Rows.OfType<PickerColumn>().Any(c => c.GroupName == "Disabled")`; the `IsChecked` assertions and `vm.ColumnsView!.Refresh()` stay. Add after the collapse: `Assert.Equal(selectedBefore, vm.SelectedColumn)`.

- [ ] **Step 4: Confirm the signal changed, and nothing else did**

Run: WPF with `-- -class "SeedBomb.Wpf.Tests.RuleColumnViewTests"`

Expected: `Total: 8, ... Failed: 0`.

Run: WPF with `-- -class "SeedBomb.Wpf.Tests.Views.RulesPageStaTests"`, then `-- -class "SeedBomb.Wpf.Tests.RuleColumnCatalogTests"`

Expected: `Total: 18` (15 + 3) and `Total: 2`, both `Failed: 0`. If a selection or draft assertion fails (WPF pushes `null` into `SelectedColumn` when rows are removed, or clears it again after the restore), stop and report: the fix belongs in `RebuildRows`, not in the assertion.

Run: `git grep -nE "ICollectionView|CollectionViewSource|CollectionViewGroup|System\.Windows" -- src/SeedBomb.Wpf/ViewModels src/SeedBomb.Wpf/Views/Controls/RuleColumnListControl.xaml.cs`

Expected: only the `using System.Windows*` lines of the code-behind.

Run: BUILD, WPF, APP.

Expected: `0 Error(s)`; `SeedBomb.Wpf.Tests  Total: 450` (439 + 8 + 3); `SeedBomb.App.Tests  Total: 106`; `Failed: 0`. This task's delta is +11: 8 in `RuleColumnViewTests`, 3 in `RulesPageStaTests`.

Manual check (lead, with the app running against fake or test data): Rules page shows four groups with counts, a group collapses and stays collapsed through search, chip, table switch and metadata retry, keyboard Tab reaches a header and Space toggles it.

- [ ] **Step 5: Commit the coherent change**

```bash
git add src/SeedBomb.Wpf/ViewModels src/SeedBomb.Wpf/Views/Controls src/SeedBomb.Wpf/Converters src/SeedBomb.Wpf/Resources/Shared.xaml src/SeedBomb.Wpf.Tests
git commit -m "Group rule columns in the view model without ICollectionView"
```
