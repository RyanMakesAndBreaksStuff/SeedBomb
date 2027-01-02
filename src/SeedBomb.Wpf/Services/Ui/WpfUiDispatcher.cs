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
