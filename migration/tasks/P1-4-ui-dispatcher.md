### Task P1-4: `RunViewModel` reaches the UI thread and its clock through `IUiDispatcher`

**Authors:** tests (Step 1, and the `tools/WpfBaseline` edits in Step 3), csharp (the rest of Step 3). Commands and rules: see `migration/MIGRATION.md`. Needs decision D-1.

**Owns:** `IUiDispatcher`, `IUiTimer`, `InlineUiDispatcher`, `WpfUiDispatcher`, and the rule "run inline when no live UI thread exists or the caller is on it".

**Files:**

- Create: `src/SeedBomb.App/Services/Ui/IUiDispatcher.cs` — contracts and the inline default
- Create: `src/SeedBomb.Wpf/Services/Ui/WpfUiDispatcher.cs`
- Modify: `src/SeedBomb.Wpf/ViewModels/RunViewModel.cs:65, 82-86, 103-112, 373-382, 1042-1052`
- Modify: `src/SeedBomb.Wpf/App.xaml.cs` — register
- Modify: `tools/WpfBaseline/Captures.cs:355-358` — drop the timer reflection (the tool is not in `SeedBomb.slnx`, so BUILD does not compile it)
- Create: `src/SeedBomb.Wpf.Tests/WpfUiDispatcherTests.cs`
- Modify: `src/SeedBomb.Wpf.Tests/RunViewModelTests.cs:17-26, 847-902`, `ConnectionManagerViewModelTests.cs:22, 986`
- Signal: `src/SeedBomb.Wpf.Tests/WpfUiDispatcherTests.cs`

No other view model changes: `ConnectionManagerViewModel`, `MainWindowViewModel` and `RuleEditorViewModel` use `SynchronizationContext`, which is portable. `RuleEditorViewModel` always posts when a context exists; leave it.

- [x] **Step 1: Establish the observable pre-change signal**

`src/SeedBomb.Wpf.Tests/WpfUiDispatcherTests.cs`:

```csharp
using System.Windows.Threading;
using SeedBomb.Services.Ui;
using Xunit;

namespace SeedBomb.Wpf.Tests;

public class WpfUiDispatcherTests
{
    [Fact]
    public void Inline_dispatcher_runs_the_action_on_the_caller()
    {
        var ran = 0;
        new InlineUiDispatcher().Post(() => ran = Environment.CurrentManagedThreadId);
        Assert.Equal(Environment.CurrentManagedThreadId, ran);
    }

    [Fact]
    public async Task Inline_timer_never_ticks()
    {
        var ticks = 0;
        var timer = new InlineUiDispatcher().CreateTimer(TimeSpan.FromMilliseconds(1), () => ticks++);
        timer.Start();
        await Task.Delay(50, TestContext.Current.CancellationToken);
        timer.Stop();
        Assert.Equal(0, ticks);
    }

    [Fact]
    public void Wpf_dispatcher_runs_inline_when_there_is_no_dispatcher()
    {
        var ran = false;
        new WpfUiDispatcher(() => null).Post(() => ran = true);
        Assert.True(ran);
    }

    [Fact]
    public void Wpf_dispatcher_runs_inline_on_the_dispatcher_thread()
    {
        var ran = false;
        var current = Dispatcher.CurrentDispatcher;
        new WpfUiDispatcher(() => current).Post(() => ran = true);
        Assert.True(ran);
    }

    [Fact]
    public void Wpf_dispatcher_runs_inline_after_shutdown()
    {
        Dispatcher? dead = null;
        var thread = new Thread(() =>
        {
            dead = Dispatcher.CurrentDispatcher;
            dead.InvokeShutdown();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        var ran = false;
        new WpfUiDispatcher(() => dead).Post(() => ran = true);
        Assert.True(ran);
    }

    [Fact]
    public async Task Wpf_dispatcher_marshals_to_a_live_pumping_thread()
    {
        var ready = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        var uiThreadId = 0;
        var thread = new Thread(() =>
        {
            uiThreadId = Environment.CurrentManagedThreadId;
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        var dispatcher = await ready.Task;

        var ranOn = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        new WpfUiDispatcher(() => dispatcher).Post(() => ranOn.SetResult(Environment.CurrentManagedThreadId));
        Assert.Equal(uiThreadId, await ranOn.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        dispatcher.InvokeShutdown();
    }
}
```

- [x] **Step 2: Capture the current signal**

Run: `dotnet build src/SeedBomb.Wpf.Tests/SeedBomb.Wpf.Tests.csproj -c Release`

Expected: fails with `error CS0246` for `InlineUiDispatcher` and `WpfUiDispatcher`.

- [x] **Step 3: Implement the minimum fix**

`src/SeedBomb.App/Services/Ui/IUiDispatcher.cs`:

```csharp
namespace SeedBomb.Services.Ui;

/// <summary>Marshals work to the UI thread and creates UI-thread timers.</summary>
public interface IUiDispatcher
{
    /// <summary>
    /// Runs <paramref name="action"/> inline when there is no live UI thread or the caller is already on it;
    /// otherwise queues it to the UI thread.
    /// </summary>
    void Post(Action action);

    /// <summary>Creates a stopped timer whose <paramref name="tick"/> runs on the UI thread.</summary>
    IUiTimer CreateTimer(TimeSpan interval, Action tick);
}

/// <summary>A repeating UI-thread timer.</summary>
public interface IUiTimer
{
    /// <summary>Starts or restarts ticking.</summary>
    void Start();

    /// <summary>Stops ticking.</summary>
    void Stop();
}

/// <summary>Default used when no front end supplies a dispatcher: runs inline, and its timers never tick.</summary>
public sealed class InlineUiDispatcher : IUiDispatcher
{
    /// <inheritdoc />
    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        action();
    }

    /// <inheritdoc />
    public IUiTimer CreateTimer(TimeSpan interval, Action tick) => NeverTicks.Instance;

    private sealed class NeverTicks : IUiTimer
    {
        public static readonly NeverTicks Instance = new();
        public void Start() { }
        public void Stop() { }
    }
}
```

A never-ticking timer matches today: a `DispatcherTimer` on an unpumped test thread never fires. A thread-pool fallback would mutate `Metrics` off the UI thread.

Phase 2 note: the Avalonia adapter captures `Dispatcher.UIThread` once on the UI thread at startup and tracks shutdown through its `ShutdownStarted` event; the interface does not change.

`src/SeedBomb.Wpf/Services/Ui/WpfUiDispatcher.cs`:

```csharp
using System.Windows;
using System.Windows.Threading;

namespace SeedBomb.Services.Ui;

/// <summary><see cref="IUiDispatcher"/> over the WPF application dispatcher.</summary>
public sealed class WpfUiDispatcher : IUiDispatcher
{
    private readonly Func<Dispatcher?> _dispatcher;

    /// <summary>Uses <see cref="Application.Current"/>'s dispatcher.</summary>
    public WpfUiDispatcher() : this(() => Application.Current?.Dispatcher) { }

    /// <summary>Test seam: supplies the dispatcher to marshal to.</summary>
    internal WpfUiDispatcher(Func<Dispatcher?> dispatcher) => _dispatcher = dispatcher;

    /// <inheritdoc />
    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        // A shut-down dispatcher (headless runs after an STA test) must not swallow the call:
        // nothing is pumping it. Run on the caller instead.
        var dispatcher = _dispatcher();
        if (dispatcher is { HasShutdownStarted: false, Thread.IsAlive: true } && !dispatcher.CheckAccess())
            dispatcher.BeginInvoke(action);
        else
            action();
    }

    /// <inheritdoc />
    public IUiTimer CreateTimer(TimeSpan interval, Action tick)
    {
        ArgumentNullException.ThrowIfNull(tick);
        var timer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher() ?? Dispatcher.CurrentDispatcher) { Interval = interval };
        timer.Tick += (_, _) => tick();
        return new WpfTimer(timer);
    }

    private sealed class WpfTimer(DispatcherTimer timer) : IUiTimer
    {
        public void Start() => timer.Start();
        public void Stop() => timer.Stop();
    }
}
```

`RunViewModel.cs`:

```csharp
    // :65 — field
    private IUiTimer? _clockTimer;
    private readonly IUiDispatcher _ui;

    // :82-86 — delete the static UiDispatcher property and its doc comment.

    // constructor: add as the LAST parameter, and assign
        RunSessionGate? sessionGate = null,
        IUiDispatcher? dispatcher = null)
        _ui = dispatcher ?? new InlineUiDispatcher();

    // :373-382
    private void OnActiveProfileChanged(object? sender, EventArgs e) => _ui.Post(NotifyRetryProfileChanged);

    // :1042-1052
    private void StartClock()
    {
        _clockTimer ??= _ui.CreateTimer(TimeSpan.FromSeconds(1), OnClockTick);
        _clockTimer.Start();
    }

    // OnClockTick loses its (object? sender, EventArgs e) parameters; its body is unchanged.
    private void OnClockTick()
```

`ShowHistorical` (`:608`) passes no dispatcher; the historical copy never starts the clock. `App.xaml.cs`, beside the `INotifier` registration: `sc.AddSingleton<IUiDispatcher, WpfUiDispatcher>();`. Without it the elapsed clock silently freezes, so Step 4 checks the registration.

`tools/WpfBaseline/Captures.cs:355-358`: delete the `_clockTimer` reflection and the `timer.GetValue(_run) is DispatcherTimer { IsEnabled: true }` clause, then `using System.Windows.Threading;` (`:5`). `IUiTimer` exposes no enabled state, so the clause could never be true; the `IsRunning` and `IsHeld` checks remain.

**Mechanical test edits** (D-1):

- `RunViewModelTests.cs:17-26`: delete the constructor, `Dispose` and `UseInlineRetryNotifications`, and remove `: IDisposable`. `new RunViewModel(...)` with no dispatcher already runs inline.
- `RunViewModelTests.cs:847-902` (`ProfileChange_NotifiesRetryImmediately`): declare `Dispatcher? ui = null;` before `:847`; at `:847` pass `dispatcher: new WpfUiDispatcher(() => ui)` to `new RunViewModel(...)`; replace `:877` (`RunViewModel.UiDispatcher = () => dispatcher;`) with `ui = dispatcher;`; in the `finally`, delete only the `UseInlineRetryNotifications();` call (`:902`). The assertions at `:857, :865, :897` do not change.
- `ConnectionManagerViewModelTests.cs`: delete the constructor at `:22` and the statement `RunViewModel.UiDispatcher = null;` at `:986`.

- [x] **Step 4: Confirm the signal changed, and nothing else did**

Run: WPF with `-- -class "SeedBomb.Wpf.Tests.WpfUiDispatcherTests"`

Expected: `Total: 6, ... Failed: 0`.

Run: WPF with `-- -method "SeedBomb.Wpf.Tests.RunViewModelTests.ProfileChange_NotifiesRetryImmediately"`

Expected: `Total: 1, ... Failed: 0`.

Run: `git grep -nE "Dispatcher|System\.Windows" -- src/SeedBomb.Wpf/ViewModels/RunViewModel.cs`

Expected: only lines containing `IUiDispatcher` or `InlineUiDispatcher`.

Run: `git grep -n "IUiDispatcher, WpfUiDispatcher" -- src/SeedBomb.Wpf/App.xaml.cs`

Expected: one line.

Run: BUILD, WPF, APP, TOOL.

Expected: `0 Error(s)`; `SeedBomb.Wpf.Tests  Total: 439` (433 + 6); `SeedBomb.App.Tests  Total: 106`; `Failed: 0`; TOOL prints `0 Warning(s)`, `0 Error(s)`.

- [x] **Step 5: Commit the coherent change**

```bash
git add src/SeedBomb.App/Services/Ui/IUiDispatcher.cs src/SeedBomb.Wpf src/SeedBomb.Wpf.Tests tools/WpfBaseline/Captures.cs
git commit -m "Route RunViewModel UI-thread work through IUiDispatcher"
```
