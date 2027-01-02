using SeedBomb.Services.Navigation;
using SeedBomb.Views.Pages;
using Xunit;

namespace SeedBomb.Wpf.Tests;

public class NavigationViewNavigatorTests
{
    [Theory]
    [InlineData(AppPage.Generate, typeof(GeneratePage))]
    [InlineData(AppPage.Profiles, typeof(ProfilesPage))]
    [InlineData(AppPage.History, typeof(HistoryPage))]
    [InlineData(AppPage.Connections, typeof(ConnectionsPage))]
    [InlineData(AppPage.Settings, typeof(SettingsPage))]
    [InlineData(AppPage.About, typeof(AboutPage))]
    [InlineData(AppPage.Rules, typeof(RulesPage))]
    [InlineData(AppPage.RunSummary, typeof(RunSummaryPage))]
    public void Every_page_maps_to_its_view_type(AppPage page, Type expected) =>
        Assert.Equal(expected, NavigationViewNavigator.PageType(page));

    [Fact]
    public void Every_enum_member_is_mapped()
    {
        foreach (var page in Enum.GetValues<AppPage>())
            Assert.NotNull(NavigationViewNavigator.PageType(page));
    }
}