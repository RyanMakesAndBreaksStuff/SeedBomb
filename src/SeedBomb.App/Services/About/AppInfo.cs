using System.Reflection;
using System.Runtime.InteropServices;

namespace SeedBomb.Services.About;

/// <summary>Canonical SeedBomb identity and project links.</summary>
public static class AppInfo
{
    /// <summary>Product name shown in the UI and notices.</summary>
    public const string ProductName = "SeedBomb";
    /// <summary>Short product description.</summary>
    public const string Description = "Synthetic data generation for Microsoft Dataverse";
    /// <summary>Author name shown in About.</summary>
    public const string Author = "Ryan Rettinger";
    /// <summary>URL of the public source repository.</summary>
    public const string SourceCodeUrl = "https://github.com/RyanMakesAndBreaksStuff/SeedBomb";
    /// <summary>URL of the project documentation.</summary>
    public const string DocumentationUrl = "https://github.com/RyanMakesAndBreaksStuff/SeedBomb/blob/master/README.md";
    /// <summary>URL for opening a new issue.</summary>
    public const string IssuesUrl = "https://github.com/RyanMakesAndBreaksStuff/SeedBomb/issues/new";

    /// <summary>Splash-tag version label, e.g. <c>V2.0.1</c>, from the project's &lt;Version&gt;.</summary>
    public static string VersionTag { get; } = "V" + ReadVersion(typeof(AppInfo).Assembly);

    /// <summary>Reads the informational version of an assembly without build metadata.</summary>
    public static string ReadVersion(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            var plus = info.IndexOf('+');
            return plus < 0 ? info : info[..plus];
        }

        return assembly.GetName().Version?.ToString(3) ?? "0.0.0";
    }

    /// <summary>Returns the running .NET runtime description.</summary>
    public static string ReadRuntime() => RuntimeInformation.FrameworkDescription;
}