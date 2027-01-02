namespace SeedBomb.Services.Navigation;

/// <summary>Every page a view model can navigate to.</summary>
public enum AppPage
{
    /// <summary>Generate wizard.</summary>
    Generate,
    /// <summary>Rule profiles manager.</summary>
    Profiles,
    /// <summary>Run history.</summary>
    History,
    /// <summary>Connection manager.</summary>
    Connections,
    /// <summary>Settings.</summary>
    Settings,
    /// <summary>About and licences.</summary>
    About,
    /// <summary>Rule editor.</summary>
    Rules,
    /// <summary>Run summary.</summary>
    RunSummary,
}
