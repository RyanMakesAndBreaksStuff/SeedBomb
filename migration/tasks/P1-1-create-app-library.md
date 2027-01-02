### Task P1-1: `SeedBomb.App` and `SeedBomb.App.Tests` exist and hold every file with no UI dependency

**Authors:** csharp (Steps 1 to 4), tests (test moves in Step 3). Commands and rules: see `migration/MIGRATION.md`. Step 3e uses the `csharp` edit grant from decision D-4.

The lead runs the two `git mv` loops in Step 3 and checks `git status` after each (decision D-11).

**Owns:** the two new projects, their references and `InternalsVisibleTo`, and the list of 46 moved source files and 9 moved test files.

**Files:**

- Create: `src/SeedBomb.App/SeedBomb.App.csproj` — UI-free library
- Create: `src/SeedBomb.App.Tests/SeedBomb.App.Tests.csproj` — its test project
- Move: 46 files from `src/SeedBomb.Wpf/` to `src/SeedBomb.App/` (list in Step 3b)
- Move: 9 files from `src/SeedBomb.Wpf.Tests/` to `src/SeedBomb.App.Tests/` (list in Step 3c)
- Modify: `src/SeedBomb.Wpf/SeedBomb.Wpf.csproj` — reference App
- Modify: `SeedBomb.slnx` — add both projects
- Modify: `src/SeedBomb.Wpf/Resources/SplashWindow.xaml:4`, `Views/Pages/ConnectionsPage.xaml:13`, `Views/Pages/HistoryPage.xaml:5` — xmlns assembly
- Modify: 8 XML doc sites in moved files (Step 3d)
- Modify: `tools/Generate-ThirdPartyNotices.ps1:25` — own-project list (D-4)
- Signal: `dotnet build src/SeedBomb.App/SeedBomb.App.csproj -c Release`, APP, WPF

- [x] **Step 1: Establish the observable pre-change signal**

```powershell
dotnet build src/SeedBomb.App/SeedBomb.App.csproj -c Release
git grep -nE "System\.Windows|Wpf\.Ui|Microsoft\.Win32|Hardcodet|ProtectedData|\bnint\b" -- src/SeedBomb.Wpf/Services/About src/SeedBomb.Wpf/Services/Diagnostics src/SeedBomb.Wpf/Services/Export src/SeedBomb.Wpf/Services/History src/SeedBomb.Wpf/Services/Profiles src/SeedBomb.Wpf/ViewModels/Controls
```

- [x] **Step 2: Capture the current signal**

Run: the commands in Step 1.

Expected: `MSB1009: Project file does not exist.`; the grep prints only lines from `Services/About/AboutDialogService.cs` (the one file in those folders that stays).

- [x] **Step 3: Implement the minimum fix**

**3a. Projects.** `src/SeedBomb.App/SeedBomb.App.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <RootNamespace>SeedBomb</RootNamespace>
    <Platforms>AnyCPU;x64</Platforms>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\SeedBomb.Core\SeedBomb.Core.csproj" />
    <ProjectReference Include="..\SeedBomb.Bulk\SeedBomb.Bulk.csproj" />
    <PackageReference Include="CommunityToolkit.Mvvm" />
  </ItemGroup>
  <ItemGroup>
    <InternalsVisibleTo Include="SeedBomb" />
    <InternalsVisibleTo Include="SeedBomb.Wpf.Tests" />
    <InternalsVisibleTo Include="SeedBomb.App.Tests" />
  </ItemGroup>
</Project>
```

The assembly is `SeedBomb.App`; the root namespace stays `SeedBomb`, so no `SeedBomb.App` namespace exists to collide with the WPF `SeedBomb.App` class.

`src/SeedBomb.App.Tests/SeedBomb.App.Tests.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <IsTestProject>true</IsTestProject>
    <NoWarn>$(NoWarn);1591</NoWarn>
    <Platforms>AnyCPU;x64</Platforms>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../SeedBomb.App/SeedBomb.App.csproj" />
    <PackageReference Include="Microsoft.NET.Test.Sdk" />
    <PackageReference Include="Moq" />
    <PackageReference Include="xunit.v3" />
  </ItemGroup>
</Project>
```

In `src/SeedBomb.Wpf/SeedBomb.Wpf.csproj`, add inside the existing `ProjectReference` item group:

```xml
    <ProjectReference Include="..\SeedBomb.App\SeedBomb.App.csproj" />
```

In `SeedBomb.slnx`, add under `/src/` and `/tests/` respectively, each with the same `<Platform Solution="*|x64" Project="x64" />` child the neighbours have:

```xml
    <Project Path="src/SeedBomb.App/SeedBomb.App.csproj">
    <Project Path="src/SeedBomb.App.Tests/SeedBomb.App.Tests.csproj">
```

**3b. Move 46 source files.** Run from the repo root:

```powershell
$files = @(
 'Services/About/AppInfo.cs','Services/About/IAboutDialogService.cs','Services/About/IEmbeddedResourceReader.cs',
 'Services/About/IThirdPartyNoticeService.cs','Services/About/IUriLauncher.cs','Services/About/ThirdPartyComponent.cs',
 'Services/About/ThirdPartyNoticeService.cs',
 'Services/Auth/AuthResult.cs','Services/Auth/CertificateLoader.cs','Services/Auth/RunSessionGate.cs',
 'Services/Connections/ConnectionProfile.cs','Services/Connections/IConnectionProfileService.cs',
 'Services/Dataverse/DataverseMetadataService.cs','Services/Dataverse/IDataverseConnectionService.cs',
 'Services/Dataverse/ILookupRecordPicker.cs','Services/Dataverse/ILookupRecordSource.cs',
 'Services/Dataverse/LookupRecordSource.cs','Services/Dataverse/MinimumLevelLogger.cs',
 'Services/Diagnostics/AppPaths.cs','Services/Diagnostics/AtomicFile.cs','Services/Diagnostics/CrashLog.cs',
 'Services/Diagnostics/FileLoggerProvider.cs',
 'Services/Export/CsvField.cs','Services/Export/ExportPaths.cs','Services/IFileDialogService.cs',
 'Services/Generation/IWpfGenerationService.cs','Services/Generation/ProgressUpdate.cs',
 'Services/Generation/RejectionClassifier.cs',
 'Services/History/IRunHistoryService.cs','Services/History/JsonRunHistoryService.cs','Services/History/RunRecord.cs',
 'Services/Navigation/IAppNavigator.cs','Services/Navigation/RulesNavigationRequest.cs',
 'Services/Profiles/IProfileService.cs','Services/Profiles/JsonProfileService.cs','Services/Profiles/Profile.cs',
 'Services/Profiles/ProfileImport.cs',
 'ViewModels/Controls/BogusRuleInputViewModel.cs','ViewModels/Controls/EntitySelectorViewModel.cs',
 'ViewModels/Controls/FieldOverridesViewModel.cs','ViewModels/Controls/FieldRulesViewModel.cs',
 'ViewModels/Controls/LookupRecordPickerViewModel.cs','ViewModels/Controls/LookupRuleInputViewModel.cs',
 'ViewModels/GenerateDraftAutosave.cs','ViewModels/IProfileBoard.cs','ViewModels/RejectionGroup.cs')
foreach ($f in $files) {
  New-Item -ItemType Directory -Force (Split-Path "src/SeedBomb.App/$f") | Out-Null
  git mv "src/SeedBomb.Wpf/$f" "src/SeedBomb.App/$f"
}
$files.Count
```

Expected output: `46`. `RulesNavigationRequest.ReturnPage` is a `System.Type?` today and compiles in App; P1-3 changes it.

**3c. Move 9 test files** (tests agent):

```powershell
foreach ($f in 'CertificateLoaderTests.cs','DataverseMetadataServiceTests.cs','EntitySelectorViewModelTests.cs',
  'FieldRulesViewModelTests.cs','JsonProfileServiceTests.cs','LookupRecordPickerViewModelTests.cs',
  'LookupRecordSourceTests.cs','RunSessionGateTests.cs','UriLauncherTests.cs') {
  git mv "src/SeedBomb.Wpf.Tests/$f" "src/SeedBomb.App.Tests/$f"
}
```

Namespaces in the moved test files do not change. No test body changes.

**3d. XML doc fixes** (App builds with docs on; paths now under `src/SeedBomb.App/`):

| File:line | Fix |
| --- | --- |
| `Services/About/AppInfo.cs:9-14, 19, 32` | add a one-line `<summary>` to each of the 8 undocumented public members |
| `Services/Profiles/IProfileService.cs:29-41` | add the missing `<param name="sourcePath">` and `<param name="ct">` |
| `Services/Profiles/JsonProfileService.cs:13` | `<see cref="...JsonSettingsService"/>` becomes `<c>JsonSettingsService</c>` |
| `Services/Connections/ConnectionProfile.cs:36` | cref to `JsonConnectionProfileService` becomes `<c>` |
| `Services/Auth/AuthResult.cs:4` | cref to `IAuthService.SignInAsync` becomes `<c>IAuthService.SignInAsync</c>` |
| `ViewModels/Controls/EntitySelectorViewModel.cs:11` | cref to `EntitySelectorControl` becomes `<c>` |
| `ViewModels/Controls/FieldOverridesViewModel.cs:25` | cref to `FieldOverridesControl` becomes `<c>` |
| `ViewModels/IProfileBoard.cs:8` | cref to `GenerateViewModel` becomes `<c>` |

Fix any further CS1591, CS1573 or CS1574 the build reports the same way. Never add `NoWarn` or turn docs off.

**3e. XAML and notices.** In the three XAML files named under **Files**, the `clr-namespace:` xmlns on the given line gains `;assembly=SeedBomb.App`. In `tools/Generate-ThirdPartyNotices.ps1:25`:

```powershell
$OwnProjects = 'SeedBomb','SeedBomb.App','SeedBomb.Core','SeedBomb.Bulk'
```

The embedded notice and licence resources stay in `SeedBomb.Wpf.csproj`: `App.xaml.cs:239-240` reads them from `typeof(App).Assembly`.

- [x] **Step 4: Confirm the signal changed, and nothing else did**

Run: `dotnet build src/SeedBomb.App/SeedBomb.App.csproj -c Release`

Expected: `0 Warning(s)`, `0 Error(s)`.

Run: `git grep -nE "System\.Windows|Wpf\.Ui|Microsoft\.Win32|Hardcodet|ProtectedData" -- src/SeedBomb.App`

Expected: no output.

Run: BUILD

Expected: `0 Error(s)` and `Validated 47 third-party components.` (the count must not rise: `SeedBomb.App` is an own project, not a component).

Run: APP, then WPF.

Expected: `SeedBomb.App.Tests  Total: 106, ... Failed: 0` and `SeedBomb.Wpf.Tests  Total: 415, ... Failed: 0`. The 106 is a static count of attributes; if the split differs, the two totals must still sum to **521**. Then CORE `332`, INTEG `12`.

Run: `git status --short | Select-String -NotMatch "^R "`

Expected: only the two new csproj files, the modified `SeedBomb.Wpf.csproj`, `SeedBomb.slnx`, three XAML files, the doc-fix files and the notices script. Every moved file shows as `R` (rename), which proves history is kept.

- [x] **Step 5: Commit the coherent change**

```bash
git add src/SeedBomb.App src/SeedBomb.App.Tests src/SeedBomb.Wpf src/SeedBomb.Wpf.Tests SeedBomb.slnx tools/Generate-ThirdPartyNotices.ps1
git commit -m "Extract SeedBomb.App with the UI-free services and view models"
```
