using SeedBomb.Services.Profiles;
using Wpf.Ui;
using Wpf.Ui.Controls;
using Wpf.Ui.Extensions;

namespace SeedBomb.Services.Ui;

/// <summary><see cref="IDialogService"/> over the WPF-UI content dialog host.</summary>
public sealed class WpfDialogService(IContentDialogService dialogs) : IDialogService
{
    /// <inheritdoc />
    public async Task<bool> ConfirmAsync(
        string title, string message, string primary, string close = "Cancel")
    {
        var result = await dialogs.ShowSimpleDialogAsync(new SimpleContentDialogCreateOptions
        {
            Title = title,
            Content = message,
            PrimaryButtonText = primary,
            CloseButtonText = close,
        });
        return result == ContentDialogResult.Primary;
    }

    /// <inheritdoc />
    public async Task<string?> AskProfileNameAsync(string suggested)
    {
        var box = new System.Windows.Controls.TextBox { Text = suggested };
        var hint = new System.Windows.Controls.TextBlock
        {
            Text = "Lowercase letters, numbers and dashes only, e.g. contact-acct",
            Margin = new System.Windows.Thickness(0, 8, 0, 0),
        };
        hint.SetResourceReference(System.Windows.FrameworkElement.StyleProperty, "DG.Tertiary");
        var dialog = new ContentDialog
        {
            Title = "Profile name",
            Content = new System.Windows.Controls.StackPanel { Children = { box, hint } },
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            IsPrimaryButtonEnabled = JsonProfileService.IsValidName(suggested),
        };
        box.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = JsonProfileService.IsValidName(box.Text);

        return await dialogs.ShowAsync(dialog, CancellationToken.None) == ContentDialogResult.Primary ? box.Text : null;
    }

    /// <inheritdoc />
    public Task ShowAlertAsync(string title, string message, string close) =>
        dialogs.ShowAlertAsync(title, message, close);
}
