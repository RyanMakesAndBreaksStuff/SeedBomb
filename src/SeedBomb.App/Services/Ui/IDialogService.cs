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
