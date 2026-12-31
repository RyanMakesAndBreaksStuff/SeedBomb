using SeedBomb.Services.Dataverse;

namespace SeedBomb.WpfBaseline.Fakes;

internal sealed class LookupRecords : ILookupRecordSource
{
    public Task<LookupRecordPage> ReadAsync(LookupSearchRequest request, CancellationToken ct) =>
        Task.FromResult(new LookupRecordPage(FakeData.LookupRows, false, null));
}
