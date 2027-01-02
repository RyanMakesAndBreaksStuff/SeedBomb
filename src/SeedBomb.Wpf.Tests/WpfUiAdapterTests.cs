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