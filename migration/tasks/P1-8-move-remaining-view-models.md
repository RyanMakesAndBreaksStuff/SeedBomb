### Task P1-8: Every view model and service that is not WPF view code lives in `SeedBomb.App`

**Authors:** csharp (Step 3), tests (test moves). Commands and rules: see `migration/MIGRATION.md`. Depends on P1-2 to P1-7.

**Owns:** `IAppTheme`, `ThemePalette` and `ThemePalettes` (the last abstraction the view models need), the home of `DefaultPaletteId`, the `System.Reflection.Assembly appAssembly` constructor parameter on `AboutViewModel`, and the Phase 1 exit check that `SeedBomb.App` has no UI framework reference.

**Files:**

- Create: `src/SeedBomb.App/Services/Theme/IAppTheme.cs` — theme contract and palette ids
- Create: `src/SeedBomb.Wpf/Services/Theme/WpfAppTheme.cs` — adapter over `DesignThemeManager`
- Create: `src/SeedBomb.Wpf/ViewModels/RuleEditorServices.cs` — split out of `RuleEditorModels.cs`, then moved with the rest
- Modify: `src/SeedBomb.Wpf/Services/Theme/DesignThemeManager.cs` (`DefaultPaletteId`, `ResolvePaletteId` forward to App), `Services/Settings/AppSettings.cs:13, 27`, `ViewModels/SettingsViewModel.cs:55, 63, 68, 77, 113, 128`, `ViewModels/AboutViewModel.cs:35`, `App.xaml.cs`, `Views/Pages/SettingsPage.xaml` (palette swatches), every XAML `xmlns` that names `SeedBomb.ViewModels` or a moved `SeedBomb.Services.*` namespace
- Move: the 23 source files in Step 3d from `src/SeedBomb.Wpf/` to `src/SeedBomb.App/`
- Move: the test files in Step 3e from `src/SeedBomb.Wpf.Tests/` to `src/SeedBomb.App.Tests/`
- Modify: `src/SeedBomb.Wpf.Tests/SeedBomb.Wpf.Tests.csproj` — link `ProfilesHost.cs` back (Step 3e)
- Modify: `src/SeedBomb.Wpf.Tests/AboutNavigationTests.cs`, `AboutViewModelTests.cs` — see "Mechanical test edits"
- Modify: `tools/WpfBaseline/` — only if a type this task moves stops it compiling (Step 4)
- Signal: `git grep -nE "System\.Windows|Wpf\.Ui" -- src/SeedBomb.App` and the suite totals

- [ ] **Step 1: Establish the observable pre-change signal**

```powershell
(git ls-files "src/SeedBomb.Wpf/ViewModels/*.cs" "src/SeedBomb.Wpf/Services/Settings/*.cs").Count
git grep -nE "DesignThemeManager|typeof\(SeedBomb\.App\)|ThemePaletteOption" -- src/SeedBomb.Wpf/ViewModels src/SeedBomb.Wpf/Services/Settings
git grep -lE "System\.Windows|Wpf\.Ui|Microsoft\.Win32" -- src/SeedBomb.Wpf/ViewModels src/SeedBomb.Wpf/Services
```

- [ ] **Step 2: Capture the current signal**

Run: the commands in Step 1.

Expected: `20` (17 view-model files left after P1-1, minus the deleted `ContentDialogServiceExtensions.cs`, plus `RuleColumnView.cs`, plus 3 settings files); the second command prints 9 lines: 6 in `SettingsViewModel.cs`, 1 in `AboutViewModel.cs` and 2 in `AppSettings.cs` (line numbers may have shifted); the third prints exactly the files that stay in Wpf: `Services/About/AboutDialogService.cs`, `Services/Dataverse/LookupRecordPickerService.cs`, `Services/FileDialogService.cs`, `Services/Navigation/NavigationViewNavigator.cs`, `Services/Theme/DesignThemeManager.cs`, `Services/TrayIconService.cs`, `Services/Ui/WpfDialogService.cs`, `Services/Ui/WpfNotifier.cs`, `Services/Ui/WpfUiDispatcher.cs`. Any other file in the third list means an earlier task is incomplete: stop and report.

- [ ] **Step 3: Implement the minimum fix**

**3a. Theme contract** — `src/SeedBomb.App/Services/Theme/IAppTheme.cs`:

```csharp
namespace SeedBomb.Services.Theme;

/// <summary>A selectable colour palette. Swatch colours are <c>#RRGGBB</c> text so no UI type is needed.</summary>
/// <param name="Id">Stable id stored in settings.</param>
/// <param name="DisplayName">Name shown in Settings.</param>
/// <param name="LightSwatch">Accent colour in light mode.</param>
/// <param name="DarkSwatch">Accent colour in dark mode.</param>
public sealed record ThemePalette(string Id, string DisplayName, string LightSwatch, string DarkSwatch);

/// <summary>Palette ids the app knows. The settings file stores these values.</summary>
public static class ThemePalettes
{
    /// <summary>Palette used when settings name none or an unknown one.</summary>
    public const string DefaultId = "kiln";

    /// <summary>Returns <paramref name="paletteId"/> when known, otherwise <see cref="DefaultId"/>.</summary>
    public static string Resolve(string? paletteId) => paletteId switch
    {
        "kiln" or "notes" => paletteId,
        _ => DefaultId,
    };
}

/// <summary>Applies the app theme. Implemented once per front end.</summary>
public interface IAppTheme
{
    /// <summary>Palettes offered in Settings.</summary>
    IReadOnlyList<ThemePalette> AvailablePalettes { get; }

    /// <summary>Applies light or dark mode with the given palette. Safe to call off the UI thread: it then does nothing.</summary>
    void Apply(bool isDark, string paletteId);
}
```

`DesignThemeManager.DefaultPaletteId` becomes `public const string DefaultPaletteId = ThemePalettes.DefaultId;` and `ResolvePaletteId` returns `ThemePalettes.Resolve(paletteId)`. `ThemePaletteConfigurationTests` asserts `"kiln"` and keeps passing unchanged.

`src/SeedBomb.Wpf/Services/Theme/WpfAppTheme.cs`: `public sealed class WpfAppTheme : IAppTheme` whose `Apply` calls `DesignThemeManager.Apply(isDark, paletteId)` and whose `AvailablePalettes` projects `DesignThemeManager.AvailablePalettes` to `ThemePalette`, formatting each swatch brush's colour as `#RRGGBB`. Register `sc.AddSingleton<IAppTheme, WpfAppTheme>();`.

**3b. Callers.**

| Where | Change |
| --- | --- |
| `AppSettings.cs:27` | `DesignThemeManager.DefaultPaletteId` becomes `ThemePalettes.DefaultId`; the cref at `:13` becomes `<see cref="IAppTheme.AvailablePalettes"/>` |
| `SettingsViewModel` | add an optional constructor parameter `IAppTheme? theme = null` (last); `:55` `ThemePalettes.DefaultId`; `:63` `public IReadOnlyList<ThemePalette> AvailablePalettes => _theme?.AvailablePalettes ?? [];`; `:68, :77` `_theme?.Apply(...)`; `:113, :128` `ThemePalettes.Resolve(...)` |
| `SettingsPage.xaml` | swatch bindings that read `LightSwatch`/`DarkSwatch` as brushes now bind strings: WPF's built-in string-to-`Brush` type conversion handles `#RRGGBB` for `Fill`/`Background`; confirm visually against the `settings` baseline |
| `AboutViewModel.cs:35` | `typeof(SeedBomb.App).Assembly` cannot be named from App. Add a required constructor parameter `System.Reflection.Assembly appAssembly`, before the optional notifier, and pass `typeof(App).Assembly` from the DI registration (`sc.AddTransient(sp => ActivatorUtilities.CreateInstance<AboutViewModel>(sp, typeof(App).Assembly))`). `AboutViewModelTests.Create()` passes `typeof(App).Assembly` too (see "Mechanical test edits") |
| `ConnectionManagerViewModel.cs:74` (`nint ParentHwnd`) | stays: `nint` is a BCL type; `MainWindow` still sets it |
| `IWpfGenerationService` / `WpfGenerationService` | names stay in Phase 1 (renaming is a public-surface change with no benefit yet) |

**3c. Split** `RuleEditorModels.cs`: move the `RuleEditorServices` type (`:82-83` and its declaration) into `ViewModels/RuleEditorServices.cs`. After P1-2 it references only `IDialogService`, `INotifier`, `ILogger` and `ILookupRecordPicker`, so both files move.

**3d. Move 23 source files:**

```powershell
$files = @(
 'Services/Settings/AppSettings.cs','Services/Settings/ISettingsService.cs','Services/Settings/JsonSettingsService.cs',
 'Services/Generation/WpfGenerationService.cs','Services/Dataverse/DataverseConnectionService.cs',
 'ViewModels/AboutViewModel.cs','ViewModels/ConnectionManagerViewModel.cs','ViewModels/GenerateProfileBridge.cs',
 'ViewModels/GenerateViewModel.cs','ViewModels/HistoryViewModel.cs','ViewModels/MainWindowViewModel.cs',
 'ViewModels/ProfilesViewModel.cs','ViewModels/RuleColumnCatalog.cs','ViewModels/RuleColumnView.cs',
 'ViewModels/RuleEditorModels.cs','ViewModels/RuleEditorServices.cs','ViewModels/RuleEditorViewModel.cs',
 'ViewModels/RuleMetadataLoader.cs','ViewModels/RulePreviewController.cs','ViewModels/RunCloseGuard.cs',
 'ViewModels/RunViewModel.cs','ViewModels/SettingsViewModel.cs','ViewModels/ViewModelBase.cs')
foreach ($f in $files) {
  New-Item -ItemType Directory -Force (Split-Path "src/SeedBomb.App/$f") | Out-Null
  git mv "src/SeedBomb.Wpf/$f" "src/SeedBomb.App/$f"
}
$files.Count
```

Expected output: `23`. Step 3c creates `RuleEditorServices.cs` under `src/SeedBomb.Wpf/ViewModels/` first, so it is one of the 23.

Then fix what the App build reports: XML docs (same rules as P1-1 Step 3d), `<see cref>` to view types become `<c>`, and add `Microsoft.Extensions.Hosting` to `SeedBomb.App.csproj` only if a moved file needs `ActivatorUtilitiesConstructor` or `IHost` types that `Microsoft.Extensions.DependencyInjection.Abstractions` (transitive) does not supply; that would be a new direct reference with an existing central version, so report it in the review. Every XAML file whose `xmlns` points at `clr-namespace:SeedBomb.ViewModels`, `SeedBomb.ViewModels.Controls`, `SeedBomb.Services.Settings` or another moved namespace gains `;assembly=SeedBomb.App`. `MainWindowViewModel`'s summary cref to `MainWindow` becomes `<c>`.

**3e. Move tests.** A test file moves when, after 3d, it references no type from `System.Windows`, `Wpf.Ui`, `SeedBomb.Views`, `SeedBomb.Converters`, `SeedBomb.App` (the WPF class) or `DesignThemeManager`.

First, in the test files named below, delete any of these `using` lines that is unused and still present (earlier tasks should have removed them; locate by text): `using SeedBomb.Views.Pages;`, `using Wpf.Ui;`, `using Wpf.Ui.Controls;`, `using SeedBomb.Wpf.Tests.Views;`, `using System.Windows.Data;`. A leftover line makes the command below skip the file. This and the "Mechanical test edits" are the only test-file edits this task allows.

Then check each candidate with:

```powershell
git grep -LE "System\.Windows|Wpf\.Ui|SeedBomb\.Views|SeedBomb\.Converters|StaFact|typeof\(App\)|\bApp\.Log|DesignThemeManager" -- "src/SeedBomb.Wpf.Tests/*.cs"
```

Every file that command lists moves with `git mv` to `src/SeedBomb.App.Tests/`, except the three source-text tests (`AboutNavigationTests.cs`, `SplashScreenAssetTests.cs`, `SplashWindowAssetTests.cs`), `ProjectLicenseTests.cs`, `CrashLogTests.cs` (calls `App.LogUnhandledException`) and `AboutViewModelTests.cs` (names `typeof(App)`, and `Views/PageViewportStaTests.cs` uses its `Create()`), which stay. Expected to move, at minimum: `AppPathsTests.cs`, `ConnectionStoreRecoveryTests.cs`, `DataverseConnectionServiceTests.cs`, `GenerateViewModelStepTests.cs`, `HistoryViewModelTests.cs`, `JsonStoreRecoveryTests.cs`, `MainWindowViewModelTests.cs`, `ProfilesHost.cs`, `ProfilesPageHandoffTests.cs`, `ProfilesViewModelPageTests.cs`, `ProfilesViewModelTests.cs`, `RuleColumnCatalogTests.cs`, `RuleColumnViewTests.cs`, `RuleEditorViewModelTests.cs`, `RuleMetadataLoaderTests.cs`, `RunCloseGuardTests.cs`, `RunViewModelLinkPhaseTests.cs`, `SettingsViewModelTests.cs`, `Performance/RuleEditorPreviewPerformanceTests.cs` (the roadmap's "move its performance test in Phase 1"). `RunViewModelTests.cs` and `ConnectionManagerViewModelTests.cs` contain STA or WPF `Dispatcher` tests: they stay whole in Wpf.Tests; do not split a file in this task. A moved file that names a helper left behind (`StaFact`, `AboutViewModelTests.Create`) stays instead. One test body changes (decision D-13): in the moved `AppPathsTests.cs`, `Failed_legacy_move_keeps_using_the_legacy_folder_and_says_so` gains `Assert.SkipUnless(OperatingSystem.IsWindows(), "An open handle blocks a folder rename only on Windows");` as its first statement; nothing else in it changes. On Windows `Skipped` is unchanged; on Linux and macOS, APP `Skipped` is one higher than the P1-7 figure for that OS. No other test body changes. The lead runs the move loops in this task (decision D-11).

`ProfileImportFlowTests.cs` and `Views/PageViewportStaTests.cs` stay and use `ProfilesHost`, so link the moved file back in `SeedBomb.Wpf.Tests.csproj`:

```xml
  <ItemGroup>
    <Compile Include="..\SeedBomb.App.Tests\ProfilesHost.cs" Link="ProfilesHost.cs" />
  </ItemGroup>
```

It compiles in both projects as it is: it is `internal`, keeps the namespace `SeedBomb.Wpf.Tests`, and once `using Wpf.Ui;` is gone it uses only Moq, the Dataverse SDK and App types.

**Mechanical test edits** (D-1; asserted values unchanged):

| File | Edit |
| --- | --- |
| `AboutNavigationTests.cs:14` | the path `src/SeedBomb.Wpf/ViewModels/SettingsViewModel.cs` becomes `src/SeedBomb.App/ViewModels/SettingsViewModel.cs`. It is the only source path in the Wpf tests that names a moved file |
| `AboutViewModelTests.cs:48-52` (`Create()`) | add the argument `typeof(App).Assembly` before the notifier |

**3f. `InternalsVisibleTo`.** `SeedBomb.App.csproj` already grants `SeedBomb`, `SeedBomb.Wpf.Tests` and `SeedBomb.App.Tests`. Nothing to add.

- [ ] **Step 4: Confirm the signal changed, and nothing else did**

Run: `git grep -nE "System\.Windows|Wpf\.Ui|Microsoft\.Win32|Hardcodet" -- src/SeedBomb.App`

Expected: no output. This is the Phase 1 exit condition.

Run: `git ls-files "src/SeedBomb.Wpf/ViewModels/*.cs"`

Expected: no output.

Run: `dotnet list src/SeedBomb.App/SeedBomb.App.csproj package`

Expected: no `WPF-UI`, no `Hardcodet.NotifyIcon.Wpf`; target framework `net10.0`.

Run: BUILD, APP, WPF, CORE, INTEG.

Expected: `0 Warning(s)`, `0 Error(s)`, `Validated 47 third-party components.`; `APP Total + WPF Total` = **584**, the sum recorded in the P1-7 commit (this task adds no tests); `SeedBomb.App.Tests  Total: 367` (179 + 188), `Skipped: 5`; `SeedBomb.Wpf.Tests  Total: 217` (405 - 188); `Failed: 0` everywhere. The split is a static count of attributes; if it differs, the two totals must still sum to 584. CORE `332`; INTEG `12`.

Run: TOOL, then `dotnet run --project tools/WpfBaseline/WpfBaseline.csproj -c Release -- "$env:TEMP\opencode\baseline-p1" --compare migration/visual/baseline`

Expected: `Differences: 0`. The tool must already build before this task starts. The tests agent adapts it only to types this task moves (`using`s and constructor calls); capture setup and values do not change. A rendering difference is a regression to fix in the app, not in the baseline.

Phase 1 exit (Ryan): the manual pass and the three-OS APP run described under "Phase exits" in `MIGRATION.md`.

- [ ] **Step 5: Commit the coherent change**

```bash
git add src/SeedBomb.App src/SeedBomb.App.Tests src/SeedBomb.Wpf src/SeedBomb.Wpf.Tests tools/WpfBaseline
git commit -m "Move the remaining view models and services into SeedBomb.App"
```
