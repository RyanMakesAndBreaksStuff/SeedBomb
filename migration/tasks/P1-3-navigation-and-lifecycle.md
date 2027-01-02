### Task P1-3: View models navigate by `AppPage` and get lifecycle calls through `IPageLifecycle`

**Authors:** tests (Step 1, and the `tools/WpfBaseline` edits in Step 3), csharp (the rest of Step 3). Commands and rules: see `migration/MIGRATION.md`. Needs decision D-1.

**Owns:** `AppPage`, `IAppNavigator.Navigate(AppPage)`, `IPageLifecycle`, the enum-to-page-type map, and the rule that a WPF page forwards WPF-UI navigation callbacks to its view model.

**Files:**

- Create: `src/SeedBomb.App/Services/Navigation/AppPage.cs`, `IPageLifecycle.cs`
- Modify: `src/SeedBomb.App/Services/Navigation/IAppNavigator.cs`, `RulesNavigationRequest.cs` (`ReturnPage`)
- Modify: `src/SeedBomb.Wpf/Services/Navigation/NavigationViewNavigator.cs` — map
- Modify: `src/SeedBomb.Wpf/ViewModels/ViewModelBase.cs` — implement `IPageLifecycle`, drop `Wpf.Ui`
- Modify: `src/SeedBomb.Wpf/ViewModels/{Generate,History,Profiles,RuleEditor,Run}ViewModel.cs`, `GenerateProfileBridge.cs` — 11 call sites and `ReturnPage` uses
- Modify: `src/SeedBomb.Wpf/Views/Pages/{Generate,Profiles,History,Settings,About}Page.xaml.cs` — forward lifecycle
- Modify: `src/SeedBomb.Wpf/Views/Windows/MainWindow.xaml.cs:58`
- Modify: `tools/WpfBaseline/Captures.cs:121` — navigation helper (the tool is not in `SeedBomb.slnx`, so BUILD does not compile it)
- Create: `src/SeedBomb.Wpf.Tests/Views/PageLifecycleStaTests.cs`, `src/SeedBomb.Wpf.Tests/NavigationViewNavigatorTests.cs`
- Modify: test files listed under "Mechanical test edits"
- Signal: the two new test files

- [x] **Step 1: Establish the observable pre-change signal**

`src/SeedBomb.Wpf.Tests/NavigationViewNavigatorTests.cs`:

```csharp
using SeedBomb.Services.Navigation;
using SeedBomb.Views.Pages;
using Xunit;

namespace SeedBomb.Wpf.Tests;

public class NavigationViewNavigatorTests
{
    [Theory]
    [InlineData(AppPage.Generate, typeof(GeneratePage))]
    [InlineData(AppPage.Profiles, typeof(ProfilesPage))]
    [InlineData(AppPage.History, typeof(HistoryPage))]
    [InlineData(AppPage.Connections, typeof(ConnectionsPage))]
    [InlineData(AppPage.Settings, typeof(SettingsPage))]
    [InlineData(AppPage.About, typeof(AboutPage))]
    [InlineData(AppPage.Rules, typeof(RulesPage))]
    [InlineData(AppPage.RunSummary, typeof(RunSummaryPage))]
    public void Every_page_maps_to_its_view_type(AppPage page, Type expected) =>
        Assert.Equal(expected, NavigationViewNavigator.PageType(page));

    [Fact]
    public void Every_enum_member_is_mapped()
    {
        foreach (var page in Enum.GetValues<AppPage>())
            Assert.NotNull(NavigationViewNavigator.PageType(page));
    }
}
```

`src/SeedBomb.Wpf.Tests/Views/PageLifecycleStaTests.cs`, in collection `StaUi`, one `[StaFact]`:
`Navigating_in_a_real_NavigationView_calls_the_view_model_exactly_once`. It builds a `Wpf.Ui.Controls.NavigationView` in a shown `Window` with the app dictionaries merged (helper pattern: `PageViewportStaTests.cs:252-264`), calls `SetServiceProvider` with a provider that returns a `HistoryPage` built on a `HistoryViewModel` whose `IRunHistoryService` fake counts `GetRunsAsync` calls, navigates to `typeof(HistoryPage)`, drains the dispatcher, and asserts the count is `1`. It then navigates to `typeof(AboutPage)` (built with `AboutViewModelTests.Create()`), drains, and asserts the History view model's load token was cancelled by checking a second fake call was not made and `OnNavigatedFromAsync` ran (the fake's `GetRunsAsync` receives a token; assert `token.IsCancellationRequested`). "Exactly once" guards against WPF-UI calling both the page and the view model after the change.

- [x] **Step 2: Capture the current signal**

Run: `dotnet build src/SeedBomb.Wpf.Tests/SeedBomb.Wpf.Tests.csproj -c Release`

Expected: fails with `error CS0246: The type or namespace name 'AppPage' could not be found` and `CS0117: 'NavigationViewNavigator' does not contain a definition for 'PageType'`.

Then, with `NavigationViewNavigatorTests.cs` temporarily excluded, run WPF with `-- -class "SeedBomb.Wpf.Tests.Views.PageLifecycleStaTests"`.

Expected: `Total: 1, ... Failed: 0`. This is the characterisation: today WPF-UI reaches `HistoryViewModel` through `DataContext` because `ViewModelBase` implements WPF-UI's `INavigationAware`. If it fails today, stop: the dispatch assumption is wrong and the task returns to the lead.

- [x] **Step 3: Implement the minimum fix**

`src/SeedBomb.App/Services/Navigation/AppPage.cs`:

```csharp
namespace SeedBomb.Services.Navigation;

/// <summary>Every page a view model can navigate to.</summary>
public enum AppPage
{
    /// <summary>Generate wizard.</summary>
    Generate,
    /// <summary>Rule profiles manager.</summary>
    Profiles,
    /// <summary>Run history.</summary>
    History,
    /// <summary>Connection manager.</summary>
    Connections,
    /// <summary>Settings.</summary>
    Settings,
    /// <summary>About and licences.</summary>
    About,
    /// <summary>Rule editor.</summary>
    Rules,
    /// <summary>Run summary.</summary>
    RunSummary,
}
```

`src/SeedBomb.App/Services/Navigation/IPageLifecycle.cs`:

```csharp
namespace SeedBomb.Services.Navigation;

/// <summary>Implemented by view models that load when their page is entered and cancel when it is left.</summary>
public interface IPageLifecycle
{
    /// <summary>Called after the page becomes current.</summary>
    Task OnNavigatedToAsync();

    /// <summary>Called when the user leaves the page.</summary>
    Task OnNavigatedFromAsync();
}
```

`IAppNavigator.cs`: `void Navigate(Type pageType);` becomes `void Navigate(AppPage page);` with the doc comment updated. `RulesNavigationRequest.ReturnPage`: `Type?` becomes `AppPage?`; its "Null means ProfilesPage" comment becomes "Null means Profiles".

`NavigationViewNavigator.cs` (keeps `using Wpf.Ui.Controls;`, adds `using SeedBomb.Views.Pages;`):

```csharp
    /// <inheritdoc />
    public void Navigate(AppPage page) => Control?.Navigate(PageType(page));

    /// <summary>The WPF page type that shows <paramref name="page"/>.</summary>
    internal static Type PageType(AppPage page) => page switch
    {
        AppPage.Generate => typeof(GeneratePage),
        AppPage.Profiles => typeof(ProfilesPage),
        AppPage.History => typeof(HistoryPage),
        AppPage.Connections => typeof(ConnectionsPage),
        AppPage.Settings => typeof(SettingsPage),
        AppPage.About => typeof(AboutPage),
        AppPage.Rules => typeof(RulesPage),
        AppPage.RunSummary => typeof(RunSummaryPage),
        _ => throw new ArgumentOutOfRangeException(nameof(page), page, null),
    };
```

`ViewModelBase.cs`: `using Wpf.Ui.Abstractions.Controls;` becomes `using SeedBomb.Services.Navigation;`; `INavigationAware` becomes `IPageLifecycle`; the summary says "so the host page can forward lifecycle calls". Method names and bodies do not change.

**Forwarding.** `GeneratePage`, `ProfilesPage`, `HistoryPage`, `SettingsPage` and `AboutPage` each add `using SeedBomb.Services.Navigation;`, `Wpf.Ui.Abstractions.Controls.INavigationAware` on the class, and these two members (`RulesPage` and `ConnectionsPage` already implement it and do not change):

```csharp
    /// <inheritdoc />
    public Task OnNavigatedToAsync() =>
        DataContext is IPageLifecycle vm ? vm.OnNavigatedToAsync() : Task.CompletedTask;

    /// <inheritdoc />
    public Task OnNavigatedFromAsync() =>
        DataContext is IPageLifecycle vm ? vm.OnNavigatedFromAsync() : Task.CompletedTask;
```

**Call sites** (`typeof(XPage)` becomes `AppPage.X`): `MainWindow.xaml.cs:58`; `GenerateViewModel.cs:845, 910, 915`; `ProfilesViewModel.cs:494, 572`; `HistoryViewModel.cs:220`; `RunViewModel.cs:852`; `RuleEditorViewModel.cs:774` (`_returnPage ?? AppPage.Profiles`), `:874`, `:904` (`_returnPage is { } page` then `Navigate(page)`), `:62` (field type `AppPage?`), `:197` (`_returnPage == AppPage.Generate`); `GenerateProfileBridge.cs:84`. Remove `using SeedBomb.Views.Pages;` from those six view-model files. `MainWindow.xaml.cs:172` (`RootNavigation.Navigate(typeof(GeneratePage))`) and the overlay `is not ConnectionsPage` checks stay: they are view code. `tools/WpfBaseline/Captures.cs:121` differs because `T` is a page type, not an `AppPage`: `_navigator.Navigate(typeof(T));` becomes `_navigator.Control?.Navigate(typeof(T));` (`_navigator` is a `NavigationViewNavigator`, whose `Control` is the live `NavigationView`).

**Mechanical test edits** (D-1): in `ProfilesPageHandoffTests.cs:102`, `RuleEditorViewModelTests.cs:262, 279, 405, 414, 422, 433, 439, 451, 472, 487, 496, 1420`, `ProfilesViewModelPageTests.cs:125`: `typeof(GeneratePage)` becomes `AppPage.Generate`, `It.IsAny<Type>()` becomes `It.IsAny<AppPage>()`. At `RuleEditorViewModelTests.cs:364` the parameter type `Type?` becomes `AppPage?` (`:374` `ReturnPage = returnPage,` then compiles unchanged). `Times` unchanged. `AboutNavigationTests.cs` reads `MainWindow.xaml` text and does not change.

After these edits, remove `using SeedBomb.Views.Pages;` from `GenerateViewModelStepTests.cs:16`, `ProfilesPageHandoffTests.cs:13`, `ProfilesViewModelPageTests.cs:5` and `RuleEditorViewModelTests.cs:11`: none of the four uses anything else from that namespace.

- [x] **Step 4: Confirm the signal changed, and nothing else did**

Run: WPF with `-- -class "SeedBomb.Wpf.Tests.NavigationViewNavigatorTests"`

Expected: `Total: 9, ... Failed: 0`.

Run: WPF with `-- -class "SeedBomb.Wpf.Tests.Views.PageLifecycleStaTests"`

Expected: `Total: 1, ... Failed: 0` (still exactly one load; a count of 2 means WPF-UI calls page and view model: remove the forwarding from that page type and report).

Run: `git grep -nE "Views\.Pages|typeof\(\w+Page\)|Wpf\.Ui" -- src/SeedBomb.Wpf/ViewModels`

Expected: no output.

Run: BUILD, WPF, APP, TOOL.

Expected: `0 Error(s)`; `SeedBomb.Wpf.Tests  Total: 433` (423 + 10); `SeedBomb.App.Tests  Total: 106`; `Failed: 0`; TOOL prints `0 Warning(s)`, `0 Error(s)`.

- [x] **Step 5: Commit the coherent change**

```bash
git add src/SeedBomb.App/Services/Navigation src/SeedBomb.Wpf src/SeedBomb.Wpf.Tests tools/WpfBaseline/Captures.cs
git commit -m "Navigate by AppPage and forward page lifecycle to view models"
```
