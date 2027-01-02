namespace SeedBomb.Services.Navigation;

/// <summary>Implemented by view models that load when their page is entered and cancel when it is left.</summary>
public interface IPageLifecycle
{
    /// <summary>Called after the page becomes current.</summary>
    Task OnNavigatedToAsync();

    /// <summary>Called when the user leaves the page.</summary>
    Task OnNavigatedFromAsync();
}
