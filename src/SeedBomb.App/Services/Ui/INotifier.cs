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
