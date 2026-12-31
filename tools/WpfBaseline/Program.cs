using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using SeedBomb.Core.Metadata;
using SeedBomb.Services;
using SeedBomb.Services.About;
using SeedBomb.Services.Auth;
using SeedBomb.Services.Connections;
using SeedBomb.Services.Dataverse;
using SeedBomb.Services.Generation;
using SeedBomb.Services.History;
using SeedBomb.Services.Profiles;
using SeedBomb.Services.Settings;
using SeedBomb.Services.Theme;
using SeedBomb.Views.Windows;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;

namespace SeedBomb.WpfBaseline;

internal static class Program
{
    private sealed record Theme(string Name, string Palette, bool Dark, (int Width, int Height)[] Sizes);

    private static readonly Theme[] Themes =
    [
        new("kiln-light", "kiln", false, [(1100, 800), (960, 560)]),
        new("kiln-dark", "kiln", true, [(1100, 800), (960, 560)]),
        new("notes-light", "notes", false, [(1100, 800)]),
        new("notes-dark", "notes", true, [(1100, 800)]),
    ];

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 0 || !ReadOptions(args, out var reverse, out var otherDirectory))
        {
            Console.Error.WriteLine("Usage: WpfBaseline <outputDir> [--reverse] [--compare <otherDir>]");
            return 2;
        }
        if (SystemParameters.HighContrast)
        {
            Console.Error.WriteLine("Turn off Windows High Contrast before capturing the baseline.");
            return 3;
        }

        var culture = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, e) => Console.Error.WriteLine($"Unhandled dispatcher error: {e.Exception}");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Console.Error.WriteLine($"Unhandled application error: {e.ExceptionObject}");
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
        app.Resources.MergedDictionaries.Add(new ThemesDictionary { Theme = ApplicationTheme.Light });
        app.Resources.MergedDictionaries.Add(new ControlsDictionary());
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/SeedBomb;component/Resources/Shared.xaml", UriKind.Absolute),
        });

        var manifest = reverse ? Captures.Manifest.Reverse() : Captures.Manifest;
        var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var theme in Themes)
        {
            foreach (var (width, height) in theme.Sizes)
            {
                foreach (var capture in manifest)
                {
                    var relative = Path.Combine(theme.Name, $"{width}x{height}", capture.Name + ".png");
                    var path = Path.Combine(args[0], relative);
                    expected.Add(relative);
                    try
                    {
                        if (File.Exists(path))
                            File.Delete(path);
                        Capture(theme, capture, width, height, path);
                        written.Add(relative);
                        Console.WriteLine($"Wrote {relative}");
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine($"Failed {relative}: {ex}");
                    }
                }
            }
        }

        var stale = Themes.SelectMany(theme => PngsUnder(Path.Combine(args[0], theme.Name)))
            .Select(path => Path.GetRelativePath(args[0], path))
            .Where(relative => !expected.Contains(relative))
            .Order(StringComparer.Ordinal)
            .ToArray();
        foreach (var relative in stale)
            Console.Error.WriteLine($"Stale: {relative}");

        Console.WriteLine($"Wrote {written.Count} of {expected.Count} captures.");
        var differences = 0;
        if (otherDirectory is not null)
        {
            differences = Compare(args[0], otherDirectory, written);
            Console.WriteLine($"Differences: {differences}");
        }
        app.Shutdown();
        if (written.Count != expected.Count || stale.Length != 0)
            return 1;
        return differences == 0 ? 0 : 4;
    }

    private static bool ReadOptions(string[] args, out bool reverse, out string? otherDirectory)
    {
        reverse = false;
        otherDirectory = null;
        for (var i = 1; i < args.Length; i++)
        {
            if (args[i] == "--reverse" && !reverse)
                reverse = true;
            else if (args[i] == "--compare" && otherDirectory is null && i + 1 < args.Length
                     && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                otherDirectory = args[++i];
            else
                return false;
        }
        return true;
    }

    private static IEnumerable<string> PngsUnder(string directory) =>
        Directory.Exists(directory) ? Directory.EnumerateFiles(directory, "*.png", SearchOption.AllDirectories) : [];

    private static int Compare(string output, string otherDirectory, HashSet<string> written)
    {
        var differences = 0;
        foreach (var relative in written.Order(StringComparer.Ordinal))
        {
            var other = Path.Combine(otherDirectory, relative);
            if (File.Exists(other) &&
                File.ReadAllBytes(Path.Combine(output, relative)).AsSpan().SequenceEqual(File.ReadAllBytes(other)))
                continue;
            differences++;
            Console.Error.WriteLine($"Differs: {relative}");
        }

        foreach (var path in PngsUnder(otherDirectory).Order(StringComparer.Ordinal))
        {
            var relative = Path.GetRelativePath(otherDirectory, path);
            if (written.Contains(relative))
                continue;
            differences++;
            Console.Error.WriteLine($"Only in other: {relative}");
        }
        return differences;
    }

    private static void Capture(Theme theme, Captures.Capture capture, int width, int height, string path)
    {
        var firstRun = capture.Error == Captures.ExpectedError.FirstRun;
        using var log = new CaptureLog();
        DesignThemeManager.Apply(theme.Dark, theme.Palette);
        using var services = CreateProvider(theme, firstRun, log);
        var window = services.GetRequiredService<MainWindow>();
        Application.Current.MainWindow = window;
        Captures? captures = null;
        System.Windows.Media.Imaging.BitmapSource bitmap;
        try
        {
            captures = new Captures(services);
            Renderer.Show(window, width, height);
            capture.Setup(captures);
            bitmap = Renderer.Render(window, width, height, captures.FreezeClockMetrics);
            log.Verify(firstRun);
            captures.Verify(capture.Error);
        }
        finally
        {
            try
            {
                captures?.Finish();
            }
            finally
            {
                window.Close();
                Renderer.Drain();
            }
        }

        try
        {
            Renderer.Write(bitmap, path);
        }
        catch
        {
            File.Delete(path);
            throw;
        }
    }

    private static ServiceProvider CreateProvider(Theme theme, bool firstRun, CaptureLog log)
    {
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Warning).AddProvider(log));
        var configure = typeof(App).GetMethod("ConfigureServices", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new MissingMethodException(typeof(App).FullName, "ConfigureServices");
        configure.Invoke(null, [services]);

        Replace<ISettingsService>(services,
            new Fakes.Settings(new AppSettings(DarkTheme: theme.Dark, PaletteId: theme.Palette)));
        var connections = new Fakes.Connections(firstRun);
        Replace<IConnectionProfileService>(services, connections);
        var auth = new Fakes.Auth(connections);
        Replace<IAuthService>(services, auth);
        var dataverse = new Fakes.DataverseConnection(auth);
        Replace<IDataverseConnectionService>(services, dataverse);
        Replace<IMetadataProvider>(services, new Fakes.Metadata(auth, dataverse));
        Replace<ILookupRecordSource>(services, new Fakes.LookupRecords());
        Replace<IRunHistoryService>(services, new Fakes.RunHistory());
        Replace<IProfileService>(services, new Fakes.Profiles(firstRun));
        Replace<IWpfGenerationService>(services, new Fakes.Generation());
        Replace<IFileDialogService>(services, new Fakes.FileDialogs());
        Replace<IUriLauncher>(services, new Fakes.UriLauncher());
        return services.BuildServiceProvider();
    }

    private static void Replace<T>(IServiceCollection services, T fake) where T : class
    {
        services.RemoveAll<T>();
        services.AddSingleton(fake);
    }
}
