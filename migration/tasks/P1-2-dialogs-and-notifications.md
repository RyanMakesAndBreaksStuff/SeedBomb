### Task P1-2: View models show dialogs and notifications through app interfaces, with WPF-UI adapters

**Authors:** tests (Step 1, and the `tools/WpfBaseline` edits in Step 3), csharp (the rest of Step 3). Commands and rules: see `migration/MIGRATION.md`. Needs decision D-1.

**Owns:** `IDialogService`, `INotifier`, `NotificationKind`, `RunOutcomeGlyph`, their WPF adapters, and the async signatures of `IFileDialogService` (`PickProfileToImportAsync`, `PickProfileExportPathAsync`). After this task no file under `src/SeedBomb.Wpf/ViewModels/` references `IContentDialogService`, `ISnackbarService`, `ControlAppearance`, `ContentDialogResult`, `SimpleContentDialogCreateOptions` or `SymbolRegular`.

**Files:**

- Create: `src/SeedBomb.App/Services/Ui/IDialogService.cs`, `INotifier.cs`, `RunOutcomeGlyph.cs` — contracts
- Create: `src/SeedBomb.Wpf/Services/Ui/WpfDialogService.cs`, `WpfNotifier.cs` — adapters
- Create: `src/SeedBomb.Wpf/Converters/RunOutcomeGlyphConverter.cs` — enum to `SymbolRegular`
- Delete: `src/SeedBomb.Wpf/ViewModels/ContentDialogServiceExtensions.cs` — logic moves into `WpfDialogService`
- Modify: `src/SeedBomb.Wpf/ViewModels/{About,ConnectionManager,Generate,History,Profiles,RuleEditor,Run,Settings}ViewModel.cs`, `RuleEditorModels.cs`, `RuleMetadataLoader.cs` — use the contracts
- Modify: `src/SeedBomb.App/Services/IFileDialogService.cs`, `src/SeedBomb.Wpf/Services/FileDialogService.cs:9,20` — async pickers
- Modify: `tools/WpfBaseline/Captures.cs:72,91`, `tools/WpfBaseline/Fakes/FileDialogs.cs` — follow the interface changes (the tool is not in `SeedBomb.slnx`, so BUILD does not compile it)
- Modify: `src/SeedBomb.Wpf/Views/Windows/MainWindow.xaml.cs:33,45`, `Views/Pages/RunSummaryPage.xaml:61`, `Resources/Shared.xaml` (converter resource), `App.xaml.cs:217-218,267-268`
- Create: `src/SeedBomb.Wpf.Tests/WpfUiAdapterTests.cs` — adapter behaviour
- Modify: test files listed under "Mechanical test edits"
- Signal: `src/SeedBomb.Wpf.Tests/WpfUiAdapterTests.cs`

**Stays on WPF-UI, unchanged:** `AboutDialogService`, `LookupRecordPickerService` and their tests (`AboutLicenseDialogTests.cs`, `Views/RulesPageStaTests.cs:360-460`), the two `MessageBox.Show` calls and the startup snackbar loop in `App.xaml.cs`.

- [x] **Step 1: Establish the observable pre-change signal**

Create `src/SeedBomb.Wpf.Tests/WpfUiAdapterTests.cs`. `StaFact` is defined in `Views/RulesPageStaTests.cs`.

```csharp
using Moq;
using SeedBomb.Services.Ui;
using SeedBomb.Wpf.Tests.Views;
using Wpf.Ui;
using Wpf.Ui.Controls;
using Xunit;

namespace SeedBomb.Wpf.Tests;

[Collection("StaUi")]
public class WpfUiAdapterTests
{
    [Theory]
    [InlineData(NotificationKind.Info, ControlAppearance.Info)]
    [InlineData(NotificationKind.Success, ControlAppearance.Success)]
    [InlineData(NotificationKind.Caution, ControlAppearance.Caution)]
    [InlineData(NotificationKind.Danger, ControlAppearance.Danger)]
    public void Notifier_maps_kind_and_never_sets_an_icon(NotificationKind kind, ControlAppearance expected)
    {
        var snackbar = new Mock<ISnackbarService>();
        new WpfNotifier(snackbar.Object).Show("t", "m", kind, TimeSpan.FromSeconds(6));
        snackbar.Verify(s => s.Show("t", "m", expected, null, TimeSpan.FromSeconds(6)), Times.Once);
    }

    [StaFact]
    public async Task Confirm_is_true_only_for_the_primary_button()
    {
        var host = new Mock<IContentDialogService>();
        host.Setup(d => d.ShowAsync(It.IsAny<ContentDialog>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ContentDialogResult.Primary);
        Assert.True(await new WpfDialogService(host.Object).ConfirmAsync("t", "m", "Delete"));

        host.Setup(d => d.ShowAsync(It.IsAny<ContentDialog>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ContentDialogResult.None);
        Assert.False(await new WpfDialogService(host.Object).ConfirmAsync("t", "m", "Delete"));
    }

    [StaFact]
    public async Task Confirm_passes_title_message_and_button_labels()
    {
        ContentDialog? shown = null;
        var host = new Mock<IContentDialogService>();
        host.Setup(d => d.ShowAsync(It.IsAny<ContentDialog>(), It.IsAny<CancellationToken>()))
            .Callback<ContentDialog, CancellationToken>((d, _) => shown = d)
            .ReturnsAsync(ContentDialogResult.None);
        await new WpfDialogService(host.Object).ConfirmAsync("Cancel run", "Body", "Cancel run", "Keep running");
        Assert.Equal("Cancel run", shown!.Title);
        Assert.Equal("Body", shown.Content);
        Assert.Equal("Cancel run", shown.PrimaryButtonText);
        Assert.Equal("Keep running", shown.CloseButtonText);
    }

    [StaFact]
    public async Task A_missing_dialog_host_throws_through_every_operation()
    {
        var host = new Mock<IContentDialogService>();
        host.Setup(d => d.ShowAsync(It.IsAny<ContentDialog>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("No dialog host"));
        var dialogs = new WpfDialogService(host.Object);
        await Assert.ThrowsAsync<InvalidOperationException>(() => dialogs.ConfirmAsync("t", "m", "OK"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => dialogs.AskProfileNameAsync("x"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => dialogs.ShowAlertAsync("t", "m", "Close"));
    }

    [StaFact]
    public async Task Profile_name_prompt_enables_save_only_for_a_valid_name_and_returns_null_on_cancel()
    {
        ContentDialog? shown = null;
        var host = new Mock<IContentDialogService>();
        host.Setup(d => d.ShowAsync(It.IsAny<ContentDialog>(), It.IsAny<CancellationToken>()))
            .Callback<ContentDialog, CancellationToken>((d, _) => shown = d)
            .ReturnsAsync(ContentDialogResult.None);
        Assert.Null(await new WpfDialogService(host.Object).AskProfileNameAsync("Not Valid"));
        Assert.Equal("Profile name", shown!.Title);
        Assert.False(shown.IsPrimaryButtonEnabled);

        host.Setup(d => d.ShowAsync(It.IsAny<ContentDialog>(), It.IsAny<CancellationToken>()))
            .Callback<ContentDialog, CancellationToken>((d, _) => shown = d)
            .ReturnsAsync(ContentDialogResult.Primary);
        Assert.Equal("contact-acct", await new WpfDialogService(host.Object).AskProfileNameAsync("contact-acct"));
        Assert.True(shown.IsPrimaryButtonEnabled);
    }
}
```

- [x] **Step 2: Capture the current signal**

Run: `dotnet build src/SeedBomb.Wpf.Tests/SeedBomb.Wpf.Tests.csproj -c Release`

Expected: build fails with `error CS0234: The type or namespace name 'Ui' does not exist in the namespace 'SeedBomb.Services'` and `CS0246` for `WpfNotifier`, `WpfDialogService`, `NotificationKind`.

- [x] **Step 3: Implement the minimum fix**

`src/SeedBomb.App/Services/Ui/IDialogService.cs`:

```csharp
namespace SeedBomb.Services.Ui;

/// <summary>Modal prompts a view model may show. Implementations throw when no dialog host is available.</summary>
public interface IDialogService
{
    /// <summary>Shows a confirmation and returns <see langword="true"/> only when the user picks <paramref name="primary"/>.</summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="message">The question shown to the user.</param>
    /// <param name="primary">Label of the confirming button, e.g. "Delete".</param>
    /// <param name="close">Label of the dismissing button.</param>
    Task<bool> ConfirmAsync(string title, string message, string primary, string close = "Cancel");

    /// <summary>Asks for a lower-kebab profile name. Returns <see langword="null"/> on cancel.</summary>
    /// <param name="suggested">Initial text in the name box.</param>
    Task<string?> AskProfileNameAsync(string suggested);

    /// <summary>Shows a message with a single dismissing button.</summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="message">Body text.</param>
    /// <param name="close">Label of the dismissing button.</param>
    Task ShowAlertAsync(string title, string message, string close);
}
```

`src/SeedBomb.App/Services/Ui/INotifier.cs`:

```csharp
namespace SeedBomb.Services.Ui;

/// <summary>Severity of a transient notification.</summary>
public enum NotificationKind
{
    /// <summary>Neutral information.</summary>
    Info,
    /// <summary>An operation succeeded.</summary>
    Success,
    /// <summary>Something needs attention but did not fail.</summary>
    Caution,
    /// <summary>An operation failed.</summary>
    Danger,
}

/// <summary>Shows transient, non-modal notifications.</summary>
public interface INotifier
{
    /// <summary>Shows one notification for <paramref name="duration"/>. Call on the UI thread. <paramref name="duration"/> must be greater than zero.</summary>
    /// <param name="title">Short heading.</param>
    /// <param name="message">Body text.</param>
    /// <param name="kind">Severity.</param>
    /// <param name="duration">How long it stays visible.</param>
    void Show(string title, string message, NotificationKind kind, TimeSpan duration);
}
```

`src/SeedBomb.App/Services/Ui/RunOutcomeGlyph.cs`:

```csharp
namespace SeedBomb.Services.Ui;

/// <summary>Icon shown beside a finished run's headline.</summary>
public enum RunOutcomeGlyph
{
    /// <summary>Every row was written.</summary>
    Success,
    /// <summary>The run finished with rejections or was cancelled.</summary>
    Warning,
    /// <summary>The run failed.</summary>
    Error,
}
```

`src/SeedBomb.Wpf/Services/Ui/WpfNotifier.cs`:

```csharp
using Wpf.Ui;
using Wpf.Ui.Controls;

namespace SeedBomb.Services.Ui;

/// <summary><see cref="INotifier"/> over the WPF-UI snackbar. No icon is ever set.</summary>
public sealed class WpfNotifier(ISnackbarService snackbar) : INotifier
{
    /// <inheritdoc />
    public void Show(string title, string message, NotificationKind kind, TimeSpan duration) =>
        snackbar.Show(title, message, kind switch
        {
            NotificationKind.Success => ControlAppearance.Success,
            NotificationKind.Caution => ControlAppearance.Caution,
            NotificationKind.Danger => ControlAppearance.Danger,
            _ => ControlAppearance.Info,
        }, null, duration);
}
```

`src/SeedBomb.Wpf/Services/Ui/WpfDialogService.cs`: a `public sealed class WpfDialogService(IContentDialogService dialogs) : IDialogService`. `ConfirmAsync` and `AskProfileNameAsync` take the bodies of the two methods in `ContentDialogServiceExtensions.cs:20-59` unchanged except that `dialogs` is the constructor parameter. `ShowAlertAsync` is:

```csharp
    /// <inheritdoc />
    public Task ShowAlertAsync(string title, string message, string close) =>
        dialogs.ShowAlertAsync(title, message, close);
```

No `try`/`catch` anywhere in the adapter: three callers rely on the exception (`ConnectionManagerViewModel.cs:366`, `RunViewModel.cs:798`, `RunViewModel.cs:872`).

`src/SeedBomb.Wpf/Converters/RunOutcomeGlyphConverter.cs`: an `IValueConverter` mapping `Success` to `SymbolRegular.CheckmarkCircle24`, `Warning` to `SymbolRegular.Warning24`, `Error` to `SymbolRegular.ErrorCircle24`; `ConvertBack` throws `NotSupportedException`. Register it in `Resources/Shared.xaml` beside the converters at `:7-16` as `RunOutcomeGlyphConverter`, and use it in the `OutcomeGlyph` binding at `RunSummaryPage.xaml:61`.

`IFileDialogService` becomes async, because Avalonia's `StorageProvider` pickers are async-only. In `src/SeedBomb.App/Services/IFileDialogService.cs`, `string? PickProfileToImport();` becomes `Task<string?> PickProfileToImportAsync();` and `string? PickProfileExportPath(string name);` becomes `Task<string?> PickProfileExportPathAsync(string name);`, doc comments kept. In WPF `FileDialogService.cs:9,20` both return `Task.FromResult<string?>(...)`. `ProfilesViewModel.cs:306, 379` await them. In `ExportAsync`, set `var name = SelectedItem.Name;` before the `:306` await and use `name` for the picker, the `_profiles.ExportAsync` call and the status message: the selection can change while an async picker is open. `tools/WpfBaseline/Fakes/FileDialogs.cs` implements the new members, each returning `Task.FromResult<string?>(null)`. No test is added and totals do not change: `Mock.Of<IFileDialogService>()` (`ProfilesHost.cs:32`) needs no edit (Moq returns a completed task holding null), and no test sets up this interface.

`tools/WpfBaseline/Captures.cs`: the `_dialogs` field (`:72`, assigned at `:91`) becomes `IDialogService`, resolved with `services.GetRequiredService<IDialogService>()` (the tool builds its container with `App.ConfigureServices`, so the registration below applies). `:59` then compiles unchanged. `using Wpf.Ui;` becomes `using SeedBomb.Services.Ui;`.

**View model edits** (type swaps only; every title, message, label and duration string stays byte-identical):

| Where | Change |
| --- | --- |
| every field, parameter and property of type `IContentDialogService` in `ViewModels/` and `RuleEditorServices` (`RuleEditorModels.cs:82`) | `IDialogService` |
| every `ISnackbarService` in `ViewModels/`, `RuleEditorServices.Snackbar` (`:83`), `RuleMetadataLoader.LogFailure` (`:108`) | `INotifier` |
| the 25 `.Show(title, message, ControlAppearance.X, null, TimeSpan)` calls in `ViewModels/` | `.Show(title, message, NotificationKind.X, TimeSpan)` |
| `RunViewModel.cs:753-761` (`ShowSimpleDialogAsync` + `ContentDialogResult.Primary`) | `return await _dialogs.ConfirmAsync("Allow risky generated values", "This run includes Bogus endpoints that can produce routable, financial, or external values. Continue?", "Allow");` |
| `RunViewModel.cs:205, 732, 902, 912` | `RunOutcomeGlyph.Success` / `.Error` / `.Warning` / `hasRejects ? .Warning : .Success` |
| `using Wpf.Ui*` lines in those files | removed; `using SeedBomb.Services.Ui;` added |
| `MainWindow.xaml.cs` | add an `IDialogService dialogs` constructor parameter; the close guard lambda at `:45` calls `dialogs.ConfirmAsync(...)`. `IContentDialogService` stays for `SetDialogHost` |
| `App.xaml.cs:218` area | add `sc.AddSingleton<IDialogService, WpfDialogService>();` and `sc.AddSingleton<INotifier, WpfNotifier>();`; `RuleEditorServices` factory at `:267-268` resolves `IDialogService` and `INotifier` |

Null handling at each call site (`_dialogs is null` branches) does not change.

**Mechanical test edits** (D-1; assertion values and `Times` unchanged):

| Files | Edit |
| --- | --- |
| `GenerateViewModelStepTests.cs:339,452,491,562,685,783,808,823,992`, `ProfileImportFlowTests.cs:279`, `ProfilesPageHandoffTests.cs:39`, `RunCloseGuardTests.cs:163`, `ProfilesHost.cs:30` | `IContentDialogService` to `IDialogService` |
| `RunViewModelTests.cs:641-644`, `ConnectionManagerViewModelTests.cs:298-303, 1028-1039`, `ProfileImportFlowTests.cs:541-551` | `Mock<IContentDialogService>` becomes `Mock<IDialogService>`; `Setup(d => d.ShowAsync(It.IsAny<ContentDialog>(), ...))` becomes `Setup(d => d.ConfirmAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))`; `ContentDialogResult.Primary` becomes `true`, `None` becomes `false`; `ThrowsAsync` and `Times` unchanged. If the call under test is the name prompt, set up `AskProfileNameAsync` returning `null` instead. The `Verify` at `ProfileImportFlowTests.cs:551` (`dialogs.Verify(d => d.ShowAsync(It.IsAny<ContentDialog>(), ...), Times.Once)`) takes the same `ConfirmAsync` expression, `Times.Once` unchanged |
| the 12 `Mock.Of<ISnackbarService>()` and 8 `new Mock<ISnackbarService>()` sites, and the `out Mock<ISnackbarService> snackbarMock` parameters at `GenerateViewModelStepTests.cs:793, 841` | `INotifier` |
| the 11 `Verify` and 1 `Setup` on `Show` (e.g. `GenerateViewModelStepTests.cs:114`, `HistoryViewModelTests.cs:214-219`, `SettingsViewModelTests.cs:58-61`) | drop the icon argument; `ControlAppearance.X` becomes `NotificationKind.X`; the `Callback<...>` type list loses `IconElement?` |

In the edited test files add `using SeedBomb.Services.Ui;`. After the edits these `using Wpf.Ui;` / `using Wpf.Ui.Controls;` lines are unused; remove them: `GenerateViewModelStepTests.cs:17-18`, `ProfilesPageHandoffTests.cs:14`, `RuleEditorViewModelTests.cs:12-13`, `ProfilesHost.cs:7`, `RunViewModelTests.cs:10-11`, `ConnectionManagerViewModelTests.cs:10-11`, `ProfileImportFlowTests.cs:15-16`, `RunCloseGuardTests.cs:10`, `HistoryViewModelTests.cs:5-6`, `SettingsViewModelTests.cs:10-11`, `AboutViewModelTests.cs:4`.

- [x] **Step 4: Confirm the signal changed, and nothing else did**

Run: WPF with `-- -class "SeedBomb.Wpf.Tests.WpfUiAdapterTests"`

Expected: `Total: 8, ... Failed: 0`.

Run: `git grep -nE "IContentDialogService|ISnackbarService|ControlAppearance|ContentDialogResult|SymbolRegular|using Wpf\.Ui" -- src/SeedBomb.Wpf/ViewModels`

Expected: only `ViewModelBase.cs` (`Wpf.Ui.Abstractions`, removed in P1-3).

Run: BUILD, WPF, APP, TOOL.

Expected: `0 Error(s)`; `SeedBomb.Wpf.Tests  Total: 423` (415 + 8); `SeedBomb.App.Tests  Total: 106`; `Failed: 0` in both; TOOL prints `0 Warning(s)`, `0 Error(s)`.

- [x] **Step 5: Commit the coherent change**

```bash
git add src/SeedBomb.App/Services/Ui src/SeedBomb.App/Services/IFileDialogService.cs src/SeedBomb.Wpf src/SeedBomb.Wpf.Tests tools/WpfBaseline/Captures.cs tools/WpfBaseline/Fakes/FileDialogs.cs
git commit -m "Put dialogs and notifications behind app interfaces"
```
