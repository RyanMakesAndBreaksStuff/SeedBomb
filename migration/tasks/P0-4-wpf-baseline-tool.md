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

- [ ] **Step 1: Establish the observable pre-change signal**

```powershell
dotnet run --project tools/WpfBaseline/WpfBaseline.csproj -c Release -- migration/visual/baseline
```

- [ ] **Step 2: Capture the current signal**

Run: the command in Step 1.

Expected: exit code 1 with `MSB1009: Project file does not exist.` and no `migration/visual/` directory.

- [ ] **Step 3: Implement the minimum fix**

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
8. Return 0 when every capture wrote a file; otherwise print each failure and return 1.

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

22 captures. Expected files: 22 x 2 sizes x 2 Kiln themes + 22 x 2 Notes themes = **132 PNGs**.

Not captured, by design: the splash window (animated, 4 s minimum), snackbars (animated), and popups that are separate windows (`ComboBox` dropdowns, context menus, tooltips). This task file is the record of those exclusions.

Dialogs are awaited tasks: start the call without awaiting, drain and render, then close the dialog by cancelling its token or calling `Hide()` before the next capture.

- [ ] **Step 4: Confirm the signal changed, and nothing else did**

Run: `dotnet run --project tools/WpfBaseline/WpfBaseline.csproj -c Release -- migration/visual/baseline`

Expected: exit code 0.

Run: `(Get-ChildItem migration/visual/baseline -Recurse -Filter *.png).Count`

Expected: `132`.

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

Known machine-dependent content, accepted: the .NET runtime version text on `about`, and fonts (`Segoe UI Variable` needs Windows 11). Baselines must all come from one machine; record its Windows build in the commit message body.

- [ ] **Step 5: Commit the coherent change**

```bash
git add tools/WpfBaseline migration/visual/baseline
git commit -m "Add the WPF baseline screenshot tool and Phase 0 baselines"
```
