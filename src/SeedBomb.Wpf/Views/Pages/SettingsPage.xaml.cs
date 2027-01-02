using SeedBomb.Services.Navigation;
using SeedBomb.ViewModels;
using System.Windows;
using System.Windows.Controls;
using Wpf.Ui.Abstractions.Controls;

namespace SeedBomb.Views.Pages;

/// <summary>Settings page with Appearance and Generation Defaults sections.</summary>
public partial class SettingsPage : Page, INavigationAware
{
    /// <summary>Initialises the page and wires the ViewModel.</summary>
    public SettingsPage(SettingsViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
        Loaded += OnPageLoaded;
    }

    private void OnPageLoaded(object sender, RoutedEventArgs e) =>
        NavigationPageLayout.PinHeightToHost(this);

    /// <inheritdoc />
    public Task OnNavigatedToAsync() =>
        DataContext is IPageLifecycle vm ? vm.OnNavigatedToAsync() : Task.CompletedTask;

    /// <inheritdoc />
    public Task OnNavigatedFromAsync() =>
        DataContext is IPageLifecycle vm ? vm.OnNavigatedFromAsync() : Task.CompletedTask;
}