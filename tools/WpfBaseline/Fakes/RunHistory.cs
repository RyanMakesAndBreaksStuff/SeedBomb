using SeedBomb.Services.History;

namespace SeedBomb.WpfBaseline.Fakes;

internal sealed class RunHistory : IRunHistoryService
{
    private readonly List<RunRecord> _runs = FakeData.CreateHistory();

    public bool Empty { get; set; }

    public Task<IReadOnlyList<RunRecord>> GetRunsAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<RunRecord>>(Empty ? [] : _runs.ToArray());

    public Task AddRunAsync(RunRecord run, CancellationToken ct = default)
    {
        _runs.Insert(0, run);
        return Task.CompletedTask;
    }

    public Task ClearAsync(CancellationToken ct = default)
    {
        _runs.Clear();
        return Task.CompletedTask;
    }
}
