using CommunityToolkit.Mvvm.ComponentModel;
using SeedBomb.Services.Navigation;

namespace SeedBomb.ViewModels;

/// <summary>
/// Base class for all page view-models. Implements <see cref="IPageLifecycle"/>
/// so the host page can forward lifecycle calls when pages are entered or left.
/// </summary>
public abstract class ViewModelBase : ObservableObject, IPageLifecycle
{
    /// <inheritdoc />
    public virtual Task OnNavigatedToAsync() => Task.CompletedTask;

    /// <inheritdoc />
    public virtual Task OnNavigatedFromAsync() => Task.CompletedTask;
}
