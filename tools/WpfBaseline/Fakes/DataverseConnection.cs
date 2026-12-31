using Microsoft.PowerPlatform.Dataverse.Client;
using SeedBomb.Services.Auth;
using SeedBomb.Services.Dataverse;

namespace SeedBomb.WpfBaseline.Fakes;

internal sealed class DataverseConnection(IAuthService auth) : IDataverseConnectionService
{
    public const string NotSignedIn = "Not signed in. Connect to an environment first.";

    public event EventHandler? ConnectionReset;

    public Task<IOrganizationServiceAsync2> GetOrganizationServiceAsync(CancellationToken ct = default) =>
        Task.FromException<IOrganizationServiceAsync2>(
            new InvalidOperationException(auth.ActiveProfile is null
                ? NotSignedIn
                : "Baseline captures do not connect to Dataverse."));

    public Task ResetAsync()
    {
        ConnectionReset?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }
}
