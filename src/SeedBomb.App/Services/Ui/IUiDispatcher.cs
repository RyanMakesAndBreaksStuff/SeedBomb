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
