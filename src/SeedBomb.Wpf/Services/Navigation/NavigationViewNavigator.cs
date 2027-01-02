using SeedBomb.Views.Pages;
using Wpf.Ui.Controls;

namespace SeedBomb.Services.Navigation;

/// <summary>Forwards navigation to the live <see cref="NavigationView"/>.</summary>
public sealed class NavigationViewNavigator : IAppNavigator
{
    /// <summary>Set from <c>MainWindow</c> on Loaded.</summary>
    public NavigationView? Control { get; set; }

    /// <inheritdoc />
    public void Navigate(AppPage page) => Control?.Navigate(PageType(page));

    /// <summary>The WPF page type that shows <paramref name="page"/>.</summary>
    internal static Type PageType(AppPage page) => page switch
    {
        AppPage.Generate => typeof(GeneratePage),
        AppPage.Profiles => typeof(ProfilesPage),
        AppPage.History => typeof(HistoryPage),
        AppPage.Connections => typeof(ConnectionsPage),
        AppPage.Settings => typeof(SettingsPage),
        AppPage.About => typeof(AboutPage),
        AppPage.Rules => typeof(RulesPage),
        AppPage.RunSummary => typeof(RunSummaryPage),
        _ => throw new ArgumentOutOfRangeException(nameof(page), page, null),
    };
}
