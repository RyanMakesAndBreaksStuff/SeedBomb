using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using SeedBomb.Core.Contracts;
using SeedBomb.Services.About;
using SeedBomb.Services.Auth;
using SeedBomb.Services.Connections;
using SeedBomb.Services.Dataverse;
using SeedBomb.Services.Generation;
using SeedBomb.Services.History;
using SeedBomb.Services.Navigation;
using SeedBomb.Services.Profiles;
using SeedBomb.ViewModels;
using SeedBomb.ViewModels.Controls;
using SeedBomb.Views.Controls;
using SeedBomb.Views.Pages;
using SeedBomb.Views.Windows;
using SeedBomb.Services.Ui;
using Wpf.Ui.Controls;

namespace SeedBomb.WpfBaseline;

internal sealed class Captures
{
    public enum ExpectedError { None, FirstRun, SignIn, RunSheet }

    public sealed record Capture(string Name, Action<Captures> Setup, ExpectedError Error = ExpectedError.None);

    private const string SignInError = "Sign-in was cancelled.";
    private const string RunFailure =
        @"Generation failed: The connection was lost after writing 210 rows. — full details in %LOCALAPPDATA%\SeedBomb\logs";

    public static IReadOnlyList<Capture> Manifest { get; } =
    [
        new("generate-step0", c => c.Generate(0)),
        new("generate-step1", c => c.Generate(1)),
        new("generate-step2", c => c.Generate(2)),
        new("generate-step3", c => c.Generate(3)),
        new("profiles", c => c.ShowProfiles(false)),
        new("profiles-import-summary", c => c.ShowProfiles(true)),
        new("history", c => c.ShowHistory(false)),
        new("history-empty", c => c.ShowHistory(true)),
        new("connections", c => c.ShowConnections(false)),
        new("connections-editing", c => c.ShowConnections(true)),
        new("settings", c => c.Navigate<SettingsPage>()),
        new("about", c => c.Navigate<AboutPage>()),
        new("rules", c => c.ShowRules()),
        new("run-summary", c => c.ShowSummary()),
        new("first-run", c => c.ShowFirstRun(), ExpectedError.FirstRun),
        new("sign-in", c => c.ShowSignIn(false)),
        new("sign-in-error", c => c.ShowSignIn(true), ExpectedError.SignIn),
        new("run-sheet-running", c => c.ShowRunSheet(linking: false, failed: false)),
        new("run-sheet-linking", c => c.ShowRunSheet(linking: true, failed: false)),
        new("run-sheet-failed", c => c.ShowRunSheet(linking: false, failed: true), ExpectedError.RunSheet),
        new("dialog-confirm", c => c.ShowCancelDialog()),
        new("dialog-profile-name", c => c.ShowDialog(ct => c._dialogs.AskProfileNameAsync("contact-acct"))),
        new("dialog-licence", c => c.ShowDialog(ct =>
            c._services.GetRequiredService<IAboutDialogService>().ShowAppLicenseAsync(
                ((AboutViewModel)c.Navigate<AboutPage>().DataContext).Version), useGenerate: false)),
        new("dialog-lookup-picker", c => c.ShowDialog(ct => c._services.GetRequiredService<ILookupRecordPicker>()
            .PickAsync(FakeData.CreateAccountLookup(), [], single: true, ct))),
    ];

    private readonly IServiceProvider _services;
    private readonly NavigationViewNavigator _navigator;
    private readonly MainWindow _window;
    private readonly MainWindowViewModel _shell;
    private readonly ConnectionManagerViewModel _connections;
    private readonly IDialogService _dialogs;
    private readonly GenerateViewModel _generate;
    private readonly EntitySelectorViewModel _selector;
    private readonly FieldOverridesViewModel _overrides;
    private readonly RunViewModel _run;
    private readonly Fakes.Generation _generation;
    private CancellationTokenSource? _dialogCancellation;
    private Task? _dialogTask;
    private Task? _runTask;
    private bool _freezeClockMetrics;
    private object? _currentPage;

    public Captures(IServiceProvider services)
    {
        _services = services;
        _window = services.GetRequiredService<MainWindow>();
        _navigator = (NavigationViewNavigator)services.GetRequiredService<IAppNavigator>();
        _shell = services.GetRequiredService<MainWindowViewModel>();
        _connections = services.GetRequiredService<ConnectionManagerViewModel>();
        _dialogs = services.GetRequiredService<IDialogService>();
        _run = services.GetRequiredService<RunViewModel>();
        _generation = (Fakes.Generation)services.GetRequiredService<IWpfGenerationService>();

        var auth = services.GetRequiredService<IAuthService>();
        var result = Renderer.Complete(auth.SignInAsync(nint.Zero));
        var lastUsed = Renderer.Complete(services.GetRequiredService<IConnectionProfileService>().GetLastUsedAsync());
        _shell.UserDisplayName = result.DisplayName ?? "";
        _shell.OrgUrl = lastUsed?.EnvironmentUrl ?? "";
        _shell.NeedsSignIn = lastUsed is not null && !result.Succeeded;

        var generatePage = services.GetRequiredService<GeneratePage>();
        _generate = generatePage.ViewModel;
        _selector = services.GetRequiredService<EntitySelectorViewModel>();
        var selector = generatePage.FindName("EntitySelectorCtrl") as EntitySelectorControl
            ?? throw new InvalidOperationException("GeneratePage has no entity selector.");
        selector.SetValue(EntitySelectorControl.ViewModelProperty, _selector);
        _selector.SelectedEntitiesChanged += (_, entities) => _generate.OnEntitiesChanged(entities);
        _overrides = (generatePage.FindName("FieldOverridesCtrl") as FieldOverridesControl)?.ViewModel
            ?? throw new InvalidOperationException("GeneratePage has no record-count control.");

        var navigation = _window.FindName("RootNavigation") as NavigationView
            ?? throw new InvalidOperationException("MainWindow has no navigation view.");
        navigation.Navigated += (_, e) => _currentPage = e.Page;
    }

    private T Navigate<T>() where T : Page
    {
        if (_currentPage is not T)
        {
            _navigator.Control?.Navigate(typeof(T));
            Renderer.Drain();
        }
        return _currentPage as T
            ?? throw new InvalidOperationException($"Navigation to {typeof(T).Name} did not complete.");
    }

    private void Generate(int step)
    {
        Navigate<GeneratePage>();
        Renderer.Complete(_selector.LoadEntitiesCommand.ExecuteAsync(null));
        _selector.SetSelection(FakeData.Entities);
        _generate.OnEntitiesChanged(FakeData.Entities);
        _generate.Seed = FakeData.Seed;
        Renderer.Complete(_generate.GoToRulesCommand.ExecuteAsync(null));
        _generate.RunId = FakeData.RunLabel;
        var profile = FakeData.CreateProfiles()[1];
        foreach (var entry in _overrides.Entries)
            entry.Count = profile.Tables.Single(table => table.Table == entry.Entity.LogicalName).Count;
        foreach (var table in profile.Tables)
        {
            if (table.Columns is null)
                continue;
            foreach (var (column, rule) in table.Columns)
                _generate.FieldRules.SetRule(table.Table, column, rule);
        }
        _generate.ActiveProfileName = profile.Name;
        _generate.IsRulesLoaded = true;
        _generate.GoToReviewCommand.Execute(null);
        if (_generate.Review is not { PreviewRows.Count: 3, Messages.Count: 0 })
            throw new InvalidOperationException("Expected three reviewed rules without validation messages.");
        _generate.CurrentStep = step;
    }

    private void ShowProfiles(bool import)
    {
        if (import)
            Generate(0);
        var vm = Navigate<ProfilesPage>().ViewModel;
        Renderer.Complete(vm.RefreshAsync());
        vm.SelectedItem = vm.Items[1];
        if (import)
            vm.PresentImport(FakeData.CreateProfiles()[1], "contact-acct.profile.json");
    }

    private void ShowHistory(bool empty)
    {
        ((Fakes.RunHistory)_services.GetRequiredService<IRunHistoryService>()).Empty = empty;
        var captureWidth = _window.Width;
        // Give the shared columns a measured starting width before the app's header
        // SizeChanged handler squeezes them to the capture viewport.
        _window.Width = 1600;
        HistoryViewModel vm;
        try
        {
            vm = (HistoryViewModel)Navigate<HistoryPage>().DataContext;
            Renderer.Settle();
        }
        finally
        {
            _window.Width = captureWidth;
            Renderer.Drain();
        }
        if (vm.Runs.Count != (empty ? 0 : 6))
            throw new InvalidOperationException($"History displayed {vm.Runs.Count} runs.");
    }

    private void ShowConnections(bool editing)
    {
        var vm = Navigate<ConnectionsPage>().ViewModel;
        if (editing)
            vm.SelectedProfile = vm.Profiles[1];
    }

    private void ShowRules()
    {
        var request = _services.GetRequiredService<RulesNavigationRequest>();
        request.Profile = FakeData.CreateProfiles()[1];
        request.TableName = "account";
        request.IsStored = true;
        var vm = Navigate<RulesPage>().ViewModel;
        vm.SelectedColumn = vm.SettableColumns.FirstOrDefault();
        if (vm.SelectedColumn is not { IsSelectable: true })
            throw new InvalidOperationException($"The Rules page has no editable column. {vm.MetadataError}");
    }

    private void ShowSummary()
    {
        Generate(3);
        _generation.Hold([]);
        _runTask = _run.ExecuteAsync(BuildRunConfig());
        Renderer.Drain();
        var runId = typeof(RunViewModel).GetProperty(nameof(RunViewModel.CurrentRunId))
            ?? throw new MissingMemberException(nameof(RunViewModel), nameof(RunViewModel.CurrentRunId));
        runId.SetValue(_run, FakeData.RunId);
        _generation.Release(FakeData.CreateResult());
        Renderer.Complete(_runTask);
        _runTask = null;
        _run.RunMetaLine = "Finished 19 Jan 2026, 14:30 · 32s · seed 12345";
        if (!_run.RetrySelectedCommand.CanExecute(null) || _run.RetryButtonLabel != "Retry 4 selected")
            throw new InvalidOperationException("Expected the live run to offer retry for its four selected rows.");
        Navigate<RunSummaryPage>();
    }

    private void ShowFirstRun()
    {
        Navigate<GeneratePage>();
        Renderer.Complete(_selector.LoadEntitiesCommand.ExecuteAsync(null));
        if (_shell.HasConnection || _shell.NeedsSignIn || _shell.OrgUrl != "" || _shell.UserDisplayName != "" ||
            _generate.Seed != 42 || _selector.Entities.Count != 0)
            throw new InvalidOperationException("First-run state is not the app's signed-out initial state.");
    }

    private void ShowSignIn(bool error)
    {
        Generate(0);
        _shell.NeedsSignIn = true;
        if (error)
            _connections.SwitchError = SignInError;
    }

    private void ShowRunSheet(bool linking, bool failed)
    {
        Generate(3);
        var elapsed = TimeSpan.FromSeconds(12);
        var progress = new List<ProgressUpdate>
        {
            new("Generating", "account", 100, 100, 1, 5, 1000, elapsed),
            new("Generating", "contact", linking ? 250 : 110, 250, 2, 5, 1000, elapsed),
        };
        if (linking)
        {
            progress.Add(new("Generating", "opportunity", 150, 150, 5, 5, 1000, elapsed));
            progress.Add(new("Linking", "", 3, 5, 0, 0, 0, elapsed));
        }
        _generation.Hold(progress);
        if (!_generate.GenerateCommand.CanExecute(null))
            throw new InvalidOperationException("The prepared wizard does not allow starting a run.");
        _runTask = failed
            ? _run.ExecuteAsync(BuildRunConfig())
            : _generate.GenerateCommand.ExecuteAsync(null);
        Renderer.Drain();
        if (!_run.IsRunning || !_run.IsSheetVisible || _run.IsIndeterminate || !_generation.IsHeld ||
            _run.IsLinking != linking || (!failed && (!_generate.IsRunning ||
                _generate.GenerateCommand.CanExecute(null) || _generate.GoBackCommand.CanExecute(null) ||
                _generate.ResetCommand.CanExecute(null))))
            throw new InvalidOperationException("The prepared run sheet did not reach its expected live state.");

        _freezeClockMetrics = true;
        if (!failed)
            return;

        // Cancel only the fake operation. Invoking ReportRunFailure on an exception resolves AppPaths.Logs.
        FinishRun();
        _run.StatusHeadline = "Failed";
        _run.LastFailureMessage = RunFailure;
    }

    private GenerationConfig BuildRunConfig()
    {
        var build = typeof(GenerateViewModel).GetMethod("BuildConfig", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingMethodException(nameof(GenerateViewModel), "BuildConfig");
        return (GenerationConfig?)build.Invoke(_generate, null)
            ?? throw new InvalidOperationException("The prepared wizard did not produce a run config.");
    }

    public void FreezeClockMetrics()
    {
        if (!_freezeClockMetrics)
            return;
        if (_run.Metrics.Count != 3 || _run.Metrics[0].Label != "Elapsed" ||
            _run.Metrics[1].Label != "Remaining" || _run.Metrics[2].Label != "Throughput")
            throw new InvalidOperationException("Unexpected run-sheet metrics.");
        _run.Metrics[0] = _run.Metrics[0] with { Value = "12s" };
        // Remaining derives from the fixed progress rate. At the link phase there are no rows left to write.
        var expectedRemaining = _run.IsLinking ? "—" : "17s";
        if (_run.Metrics[1].Value != expectedRemaining || _run.Metrics[2].Value != "1,000/min")
            throw new InvalidOperationException("Unexpected remaining or throughput from the fixed progress.");
    }

    private void ShowDialog(Func<CancellationToken, Task> show, bool useGenerate = true)
    {
        if (useGenerate)
            Generate(0);
        _dialogCancellation = new CancellationTokenSource();
        _dialogTask = show(_dialogCancellation.Token);
        Renderer.Drain();
        if (_dialogTask.IsCompleted)
        {
            Renderer.Complete(_dialogTask);
            throw new InvalidOperationException("The dialog closed before it could be captured.");
        }
        if (!Visible<ContentDialog>(_window).Any())
            throw new InvalidOperationException("The open dialog is not visible in MainWindow.");
    }

    private void ShowCancelDialog()
    {
        ShowRunSheet(linking: false, failed: false);
        ShowDialog(_ => _run.CancelCommand.ExecuteAsync(null), useGenerate: false);
    }

    public void Finish()
    {
        try
        {
            foreach (var dialog in Visible<ContentDialog>(_window).ToArray())
                dialog.Hide();
            _dialogCancellation?.Cancel();
            if (_dialogTask is not null)
                Renderer.Complete(_dialogTask);
        }
        finally
        {
            _dialogCancellation?.Dispose();
            FinishRun();
        }
    }

    private void FinishRun()
    {
        _generation.Release();
        if (_runTask is not null)
        {
            try
            {
                Renderer.Complete(_runTask);
            }
            catch (OperationCanceledException) when (_runTask.IsCanceled)
            {
                // The real run's finally block stopped its timer before completing this task.
            }
            _runTask = null;
        }
        var timer = typeof(RunViewModel).GetField("_clockTimer", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(nameof(RunViewModel), "_clockTimer");
        if (_run.IsRunning || _generate.IsRunning || _generation.IsHeld ||
            timer.GetValue(_run) is DispatcherTimer { IsEnabled: true })
            throw new InvalidOperationException("The baseline run did not stop.");
    }

    private static IEnumerable<T> Visible<T>(DependencyObject root) where T : UIElement
    {
        if (root is T { IsVisible: true } match)
            yield return match;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            foreach (var child in Visible<T>(VisualTreeHelper.GetChild(root, i)))
                yield return child;
        }
    }

    public void Verify(ExpectedError error)
    {
        RequireMessage("Entity list", _selector.ErrorMessage,
            error == ExpectedError.FirstRun ? $"Failed to load entities: {Fakes.DataverseConnection.NotSignedIn}" : "");
        RequireMessage("Sign-in", _connections.SwitchError, error == ExpectedError.SignIn ? SignInError : "");
        RequireMessage("Run sheet", _run.LastFailureMessage, error == ExpectedError.RunSheet ? RunFailure : "");
        if (error == ExpectedError.FirstRun && _window.FindName("FirstRunOverlay") is not UIElement { IsVisible: true } ||
            error == ExpectedError.SignIn && _window.FindName("SignInErrorBanner") is not UIElement { IsVisible: true } ||
            error == ExpectedError.RunSheet && (!_run.IsSheetVisible || _run.StatusHeadline != "Failed"))
            throw new InvalidOperationException($"The expected {error} error surface is not visible.");
        if (_dialogTask is not null && (_dialogTask.IsCompleted || !Visible<ContentDialog>(_window).Any()))
            throw new InvalidOperationException("The dialog did not remain visible through rendering.");

        if (_currentPage is ProfilesPage profiles)
        {
            var vm = profiles.ViewModel;
            RequireMessage("Profiles status", vm.StatusMessage);
            RequireMessage("Profiles schema", vm.SchemaErrorMessage);
            RequireMessage("Profiles import warnings", vm.ImportAdjustedMessage);
            RequireMessage("Profiles import errors", vm.ImportNotImportedMessage);
            if (vm.HasError || vm.HasImportInfo != vm.ShowImportSummary || vm.HasImportApplied != vm.ShowImportSummary)
                throw new InvalidOperationException("Unexpected Profiles InfoBar state.");
        }
        if (_currentPage is RulesPage rules)
            RequireMessage("Rules metadata", rules.ViewModel.MetadataError);

        foreach (var picker in Visible<LookupRecordPicker>(_window))
        {
            if (picker.DataContext is not LookupRecordPickerViewModel vm)
                throw new InvalidOperationException("The lookup picker has no view model.");
            RequireMessage("Lookup picker", vm.ErrorMessage);
            if (vm.Results.Count != 8 || vm.IsBusy)
                throw new InvalidOperationException("The lookup picker did not finish loading eight records.");
        }
        if (Visible<Snackbar>(_window).Any())
            throw new InvalidOperationException("A snackbar is visible.");
    }

    private static void RequireMessage(string surface, string? actual, string expected = "")
    {
        if (!string.Equals(actual ?? "", expected, StringComparison.Ordinal))
            throw new InvalidOperationException($"{surface}: expected '{expected}', observed '{actual}'.");
    }
}
