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
