using Microsoft.Xrm.Sdk.Metadata;
using SeedBomb.Core.Contracts;
using SeedBomb.Core.Metadata;
using SeedBomb.Services.Auth;
using SeedBomb.Services.Dataverse;

namespace SeedBomb.WpfBaseline.Fakes;

internal sealed class Metadata(IAuthService auth, IDataverseConnectionService connection) : IMetadataProvider
{
    public Task<EntityMetadata> GetEntityAsync(string logicalName, CancellationToken ct = default) =>
        Task.FromResult(FakeData.CreateMetadata(logicalName));

    public Task<IReadOnlyList<EntityMetadata>> GetEntitiesAsync(string[] logicalNames, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<EntityMetadata>>(logicalNames.Select(FakeData.CreateMetadata).ToArray());

    public async Task<IReadOnlyList<EntitySummary>> ListUserEntitiesAsync(CancellationToken ct = default)
    {
        if (auth.ActiveProfile is null)
            await connection.GetOrganizationServiceAsync(ct);
        return FakeData.Entities;
    }
}
