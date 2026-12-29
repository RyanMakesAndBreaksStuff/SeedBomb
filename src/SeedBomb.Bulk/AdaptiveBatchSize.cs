namespace SeedBomb.Bulk;

/// <summary>
/// Rows per <c>CreateMultiple</c> for one table. Starts at the configured size, halves after a client
/// timeout, and returns to the configured size after <see cref="RecoveryCalls"/> clean calls.
/// Call duration alone never changes the size. Thread-safe because parallel workers observe calls concurrently.
/// </summary>
/// <param name="configured">The run's configured batch size; the starting size and the ceiling.</param>
public sealed class AdaptiveBatchSize(int configured)
{
    /// <summary>Clean calls after a halving before the size doubles back toward the configured size.</summary>
    public const int RecoveryCalls = 2;

    private const int Floor = 25;
    private readonly object _lock = new();
    private readonly int _configured = Math.Max(1, configured);
    private int _current = Math.Max(1, configured);
    private int _cleanSinceTimeout = -1;   // -1: no halving pending recovery

    /// <summary>Rows the next batch should carry.</summary>
    public int Current
    {
        get { lock (_lock) return _current; }
    }

    /// <summary>Records a call that completed. After a halving, enough clean calls double the size back.</summary>
    public void ObserveCall()
    {
        lock (_lock)
        {
            if (_cleanSinceTimeout < 0 || ++_cleanSinceTimeout < RecoveryCalls)
                return;
            _current = Math.Min(_configured, _current * 2);
            _cleanSinceTimeout = _current < _configured ? 0 : -1;
        }
    }

    /// <summary>Halves the size after a client timeout, not below the floor or the configured size.</summary>
    public void ObserveTimeout()
    {
        lock (_lock)
        {
            _current = Math.Max(Math.Min(Floor, _configured), _current / 2);
            _cleanSinceTimeout = 0;
        }
    }
}
