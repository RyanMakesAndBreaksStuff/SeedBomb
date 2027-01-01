### Task P0-4: `tools/WpfBaseline` renders every WPF page and overlay to PNG with fake data

**Author:** tests. Commands and rules: see `migration/MIGRATION.md`.

**Owns:** the capture manifest (names, themes, sizes) and the baseline PNGs under `migration/visual/baseline/`. Phase 3 page tasks compare Avalonia against these names.

**Files:**

- Create: `tools/WpfBaseline/WpfBaseline.csproj` — WPF exe referencing `SeedBomb.Wpf`
- Create: `tools/WpfBaseline/app.manifest` — DPI-unaware so every machine renders at 96 DPI
- Create: `tools/WpfBaseline/Program.cs` — STA entry point, theme loop, capture loop, exit code
- Create: `tools/WpfBaseline/Captures.cs` — the manifest below as data, plus the per-capture setup action
- Create: `tools/WpfBaseline/Renderer.cs` — sizing, dispatcher drain, `RenderTargetBitmap` to PNG
- Create: `tools/WpfBaseline/Fakes/*.cs` — one hand-written fake per service listed below
- Create: `tools/WpfBaseline/FakeData.cs` — fixed metadata, profiles, history and run results
- Create: `migration/visual/baseline/**/*.png` — tool output (committed by the lead)
- Signal: `dotnet run --project tools/WpfBaseline/WpfBaseline.csproj -c Release -- migration/visual/baseline` — PNG count and exit code

Not in `SeedBomb.slnx`: the tool is run by project path, and no agent may edit the solution for it. No new package: fakes are hand-written, not Moq.

- [x] **Step 1: Establish the observable pre-change signal**

```powershell
dotnet run --project tools/WpfBaseline/WpfBaseline.csproj -c Release -- migration/visual/baseline
```

- [x] **Step 2: Capture the current signal**

Run: the command in Step 1.

Expected: exit code 1 with `The provided file path does not exist: tools/WpfBaseline/WpfBaseline.csproj.` and no `migration/visual/` directory. (Observed Dec 29 at `edc217e` on SDK 10.0.405; the plan first predicted the `MSB1009` wording.)

- [x] **Step 3: Implement the minimum fix**

`tools/WpfBaseline/WpfBaseline.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0-windows10.0.17763.0</TargetFramework>
    <UseWPF>true</UseWPF>
    <RootNamespace>SeedBomb.WpfBaseline</RootNamespace>
    <ApplicationManifest>app.manifest</ApplicationManifest>
    <GenerateDocumentationFile>false</GenerateDocumentationFile>
    <Platforms>AnyCPU;x64</Platforms>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\..\src\SeedBomb.Wpf\SeedBomb.Wpf.csproj" />
    <PackageReference Include="WPF-UI" />
    <PackageReference Include="Microsoft.Extensions.Hosting" />
  </ItemGroup>
  <ItemGroup>
    <!-- pack://application:,,,/Resources/... resolves against the entry assembly. -->
    <Resource Include="..\..\src\SeedBomb.Wpf\Resources\logo.ico" Link="Resources\logo.ico" />
    <Resource Include="..\..\src\SeedBomb.Wpf\Resources\logo-dark.ico" Link="Resources\logo-dark.ico" />
    <Resource Include="..\..\src\SeedBomb.Wpf\Resources\logo-light.png" Link="Resources\logo-light.png" />
    <Resource Include="..\..\src\SeedBomb.Wpf\Resources\logo-dark.png" Link="Resources\logo-dark.png" />
  </ItemGroup>
</Project>
```

`tools/WpfBaseline/app.manifest`:

```xml
<?xml version="1.0" encoding="utf-8"?>
<assembly manifestVersion="1.0" xmlns="urn:schemas-microsoft-com:asm.v1">
  <assemblyIdentity version="1.0.0.0" name="SeedBomb.WpfBaseline" />
  <application xmlns="urn:schemas-microsoft-com:asm.v3">
    <windowsSettings>
      <dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">false</dpiAware>
    </windowsSettings>
  </application>
</assembly>
```

**Program contract** (`Program.cs`, `[STAThread] static int Main(string[] args)`):

1. `args[0]` is the output directory. Missing: print usage, return 2.
2. Return 3 with a message if `SystemParameters.HighContrast` is true.
3. Set `CultureInfo.DefaultThreadCurrentCulture` and `DefaultThreadCurrentUICulture` to `en-US`.
4. Create `new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }`. Never construct `SeedBomb.App`: its `OnStartup` starts the real host and sign-in.
5. Merge `new ThemesDictionary { Theme = ApplicationTheme.Light }`, `new ControlsDictionary()`, and `pack://application:,,,/SeedBomb;component/Resources/Shared.xaml`, as `src/SeedBomb.Wpf.Tests/Views/PageViewportStaTests.cs:252-264` does.
6. For each theme in the manifest: call `DesignThemeManager.Apply(isDark, paletteId)`, then build a **fresh** service provider and `MainWindow` (step 7), run every capture, close the window.
7. Service provider: `new ServiceCollection()`, `AddLogging()`, then invoke private static `App.ConfigureServices` by reflection (as `AboutLicenseDialogTests.cs:71-86` does), then register the fakes below so they win. Never resolve `TrayIconService`.
8. Return 0 when every capture wrote a file; otherwise print each failure and return 1. A capture also fails when the app logged a warning or error during it, or when an error surface it did not declare is showing. A PNG under the output's theme directories that is not in the manifest is printed as `Stale:` and returns 1.
9. Optional arguments after the output directory (added by the lead during execution): `--compare <otherDir>` compares each written PNG byte for byte with the same relative path under `<otherDir>`, also counts files that exist only there, prints `Differences: N`, and returns 4 when N is not 0. `--reverse` runs the manifest in reverse order within each theme and size, to prove no capture depends on the one before it.

**Fakes** (`Fakes/`, each returns completed tasks and never touches disk, network, MSAL or Dataverse): `ISettingsService` (returns `AppSettings` with the theme currently being captured, so `SettingsViewModel` does not re-apply another one), `IConnectionProfileService`, `IAuthService`, `IDataverseConnectionService`, `IMetadataProvider`, `ILookupRecordSource`, `IRunHistoryService`, `IProfileService`, `IWpfGenerationService`, `IFileDialogService`, `IUriLauncher`. `IThirdPartyNoticeService` stays real (it reads embedded resources). `IAppNavigator` stays real: `MainWindow` casts it to `NavigationViewNavigator`.

**Fake data** (`FakeData.cs`): two connection profiles (`Contoso Dev` OAuth, `Contoso Test` ClientSecret, URLs under `contoso.crm.dynamics.com`, no secret values); tables `account`, `contact`, `opportunity` with at least 12 attributes each covering every `RuleColumnCatalog` group; three rule profiles; six `RunRecord`s covering Success, Rejected, Cancelled and Failed, all dated in 2026-01; one `GenerationResult` with two rejection groups. No `DateTime.Now`: after `RunViewModel.ApplyResult`, overwrite `RunMetaLine` with a fixed string. Fixed `RunId` and seed `12345`.

**Renderer contract** (`Renderer.cs`):

- Set `window.Width`/`Height` after `Show()` (this overrides the work-area clamp in `MainWindow.OnSourceInitialized`), drain the dispatcher to `DispatcherPriority.ApplicationIdle`, wait 400 ms, drain again. The wait covers the 150 ms preview debounce and WPF-UI transitions.
- Render `(FrameworkElement)window.Content` with `RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32)` and `PngBitmapEncoder`.
- Fail the capture if the root's `ActualWidth`/`ActualHeight` differ from the requested size.
- `Keyboard.ClearFocus()` before rendering. Keep every busy flag false so no `ProgressRing` spins.

**Generate page:** before navigating, resolve the singleton `GeneratePage`, find its `EntitySelectorControl` and call `SetValue(EntitySelectorControl.ViewModelProperty, vm)`; otherwise its `OnLoaded` casts `Application.Current` to `App` and throws. Forward `vm.SelectedEntitiesChanged` to `GenerateViewModel.OnEntitiesChanged`. Populate in this order: `OnEntitiesChanged`, `FieldRules.SetRule`, `ActiveProfileName`, `IsRulesLoaded`, `Review`, then `CurrentStep`.

**Themes** (directory names):

| Directory | Palette | Dark | Sizes |
| --- | --- | --- | --- |
| `kiln-light` | `kiln` | false | 1100x800, 960x560 |
| `kiln-dark` | `kiln` | true | 1100x800, 960x560 |
| `notes-light` | `notes` | false | 1100x800 |
| `notes-dark` | `notes` | true | 1100x800 |

**Capture manifest** (file name is `<name>.png`; path is `<output>/<theme>/<WxH>/<name>.png`):

| Name | Setup |
| --- | --- |
| `generate-step0` to `generate-step3` | Generate page, `CurrentStep` 0 to 3, three tables selected, rules loaded |
| `profiles` | Profiles page, second profile selected |
| `profiles-import-summary` | `ProfilesViewModel.PresentImport(profile, label)` |
| `history` | History page with the six runs |
| `history-empty` | History page, fake returns no runs |
| `connections` | Connections page, two profiles, first connected |
| `connections-editing` | `SelectedProfile` set to the ClientSecret profile |
| `settings` | Settings page |
| `about` | About page |
| `rules` | Rules page through the DI constructor with `RulesNavigationRequest.Profile` and `TableName` set; first settable column selected |
| `run-summary` | Run summary page after `ApplyResult` |
| `first-run` | Generate page, fake profile store empty |
| `sign-in` | `HasConnection` and `NeedsSignIn` true |
| `sign-in-error` | as `sign-in`, `ConnectionManagerViewModel.SwitchError = "Sign-in was cancelled."` |
| `run-sheet-running` | `IsSheetVisible`, `IsRunning`, `IsIndeterminate=false`, `OverallPercent=42`, metrics, tables and activity filled |
| `run-sheet-linking` | as above with `IsLinking`, `LinkPercent=60` |
| `run-sheet-failed` | `IsRunning=false`, `LastFailureMessage` set |
| `dialog-confirm` | `IContentDialogService.ConfirmAsync("Cancel run", ...)` left open while rendering |
| `dialog-profile-name` | `AskProfileNameAsync("contact-acct")` left open |
| `dialog-licence` | `IAboutDialogService.ShowAppLicenseAsync` left open |
| `dialog-lookup-picker` | `ILookupRecordPicker.PickAsync` with eight fake records left open |

24 captures. Expected files: 24 x 2 sizes x 2 Kiln themes + 24 x 2 Notes themes = **144 PNGs**. (The plan first said 22 and 132; that was a miscount of this table, found in review.)

**Fidelity rule (added after review, `migration/reviews/P0-4.md`):** content the app computes (strings, metrics, enabled states, lists) must come from the app's own code path run against fakes. A value is assigned by hand only where the real path would touch disk, the clock, the network or machine-specific text, and then it copies the app's format exactly. The `run-sheet-*`, `run-summary`, `first-run` and `dialog-confirm` rows above describe the state to reach, not labels to type in.

Not captured, by design: the splash window (animated, 4 s minimum), snackbars (animated), and popups that are separate windows (`ComboBox` dropdowns, context menus, tooltips). This task file is the record of those exclusions.

Dialogs are awaited tasks: start the call without awaiting, drain and render, then close the dialog by cancelling its token or calling `Hide()` before the next capture.

- [x] **Step 4: Confirm the signal changed, and nothing else did**

Run: `dotnet run --project tools/WpfBaseline/WpfBaseline.csproj -c Release -- migration/visual/baseline`

Expected: exit code 0.

Run: `(Get-ChildItem migration/visual/baseline -Recurse -Filter *.png).Count`

Expected: `144`.

Run (determinism): run the tool again into `$env:TEMP\opencode\baseline2`, then

```powershell
$a = Get-ChildItem migration/visual/baseline -Recurse -Filter *.png | Get-FileHash | ForEach-Object Hash
$b = Get-ChildItem "$env:TEMP\opencode\baseline2" -Recurse -Filter *.png | Get-FileHash | ForEach-Object Hash
(Compare-Object $a $b).Count
```

Expected: `0`. A non-zero count names a non-deterministic capture: fix its setup, do not drop it.

Run: `Test-Path "$env:LOCALAPPDATA\SeedBomb\history.json"` before and after, comparing `LastWriteTime` of that folder's files.

Expected: unchanged. The tool must not write to the real data folder.

Run: `git status --short`

Expected: only `tools/WpfBaseline/` and `migration/visual/baseline/` are new. Then BUILD: `0 Error(s)`; WPF: `Total: 521, ... Failed: 0`.

Run (order independence): the tool with `--reverse --compare migration/visual/baseline` into another temp directory.

Expected: `Differences: 0`.

Known machine-dependent content, accepted: the .NET runtime version text on `about`, fonts (`Segoe UI Variable` needs Windows 11), and the Windows accent colour. `DesignThemeManager.Apply` lets WPF-UI take the system accent (`DesignThemeManager.cs:79-81`), so primary dialog buttons, `ui:Button` Primary and `ToggleSwitch` are drawn in it, not in the palette. On the baseline machine the accent is `#69797E`.

Known app defect recorded in the baseline, not fixed here: the active wizard step numeral is unreadable in both Notes themes (`GeneratePage.xaml:64, 87-92`). Fixed in P0-6 (`07df4cf`), which regenerated the affected baselines.

Known values still set by hand (everything else on these captures comes from the app's code run against fakes):

- `run-sheet-*`: Elapsed is overwritten with `12s` just before rendering (clock). Remaining and Throughput are the app's own results from the fixed progress.
- `run-sheet-failed`: the run goes through the app's run path and is then stopped; headline `Failed` and the message are set by hand in the app's format with the literal path `%LOCALAPPDATA%\SeedBomb\logs`, because the app's failure path resolves the real log folder. The sheet stays open because `KeepRunSheetOpen` defaults to true. The app also shows an error snackbar here; snackbars are excluded.
- `run-summary`: the "Finished ..." line (clock) and the run id.
- `sign-in-error`: `SwitchError` text, so no interactive sign-in is started.

Unverified against the running app: `history`. The capture lays the page out at 1600 wide and then resizes to the capture width, so `HistoryPage.OnHeaderSizeChanged` squeezes the columns to fit. Without that resize the right-hand columns (Duration, Status) were clipped, every time in the first version of the tool and intermittently in the second. The baseline therefore shows the layout the app reaches after any window resize. Whether the real app clips those columns on first navigation at 1100 wide is not known; if it does, that is an app defect the baseline does not show. Ryan to check in the real app.

Observed once and not explained: one `--reverse` run during the fix round exited before printing its summary. The tool now prints unhandled dispatcher and process exceptions. Six later full runs on the final code (three by the author, three by the lead) completed with exit 0.

Known remaining risk: fakes replace services by name, so a service added to `App.ConfigureServices` later stays real in this tool until someone adds a fake for it. Baselines must all come from one machine; record its Windows build in the commit message body.

- [x] **Step 5: Commit the coherent change**

```bash
git add tools/WpfBaseline migration/visual/baseline
git commit -m "Add the WPF baseline screenshot tool and Phase 0 baselines"
```
