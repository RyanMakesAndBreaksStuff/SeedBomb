using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SeedBomb.Services.History;
using SeedBomb.Wpf.Tests;
using SeedBomb.ViewModels;
using SeedBomb.Views.Pages;
using System.Windows;
using System.Windows.Threading;
using Wpf.Ui;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using Wpf.Ui.Markup;
using Xunit;

namespace SeedBomb.Wpf.Tests.Views;

[Collection("StaUi")]
public sealed class PageLifecycleStaTests
{
    [StaFact]
    public void Navigating_in_a_real_NavigationView_calls_the_view_model_exactly_once()
    {
        Window? window = null;
        try
        {
            EnsureApplication();

            // Counting fake for IRunHistoryService
            var historyFake = new Mock<IRunHistoryService>();
            var callCount = 0;
            CancellationToken? receivedToken = null;
            historyFake
                .Setup(s => s.GetRunsAsync(It.IsAny<CancellationToken>()))
                .Callback<CancellationToken>(ct =>
                {
                    callCount++;
                    receivedToken = ct;
                })
                .Returns(Task.FromResult<IReadOnlyList<RunRecord>>([]));

            // Build pages
            var historyVm = new HistoryViewModel(
                historyFake.Object,
                NullLogger<HistoryViewModel>.Instance);
            var historyPage = new HistoryPage(historyVm);

            var aboutVm = AboutViewModelTests.Create();
            var aboutPage = new AboutPage(aboutVm);

            // IServiceProvider that returns the pre-built pages
            var provider = new Mock<IServiceProvider>();
            provider.Setup(p => p.GetService(typeof(HistoryPage))).Returns(historyPage);
            provider.Setup(p => p.GetService(typeof(AboutPage))).Returns(aboutPage);

            var nav = new NavigationView();
            nav.SetServiceProvider(provider.Object);

            window = new Window
            {
                Content = nav,
                SizeToContent = SizeToContent.WidthAndHeight,
                ShowInTaskbar = false,
                ShowActivated = false,
                WindowStyle = WindowStyle.ToolWindow,
            };
            window.Show();

            // Navigate to History
            Assert.True(nav.Navigate(typeof(HistoryPage)));
            Flush();
            Flush();

            Assert.Equal(1, callCount);

            // Navigate to About
            Assert.True(nav.Navigate(typeof(AboutPage)));
            Flush();
            Flush();

            Assert.Equal(1, callCount);
            Assert.NotNull(receivedToken);
            Assert.True(receivedToken!.Value.IsCancellationRequested);
        }
        finally
        {
            window?.Close();
        }
    }

    private static void Flush() =>
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);

    private static void EnsureApplication()
    {
        if (Application.Current is not null)
            return;

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ThemesDictionary { Theme = ApplicationTheme.Light });
        app.Resources.MergedDictionaries.Add(new ControlsDictionary());
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri(
                "pack://application:,,,/SeedBomb;component/Resources/Shared.xaml",
                UriKind.Absolute),
        });
    }
}