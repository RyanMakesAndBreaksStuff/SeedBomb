using SeedBomb.Services.Connections;

namespace SeedBomb.WpfBaseline.Fakes;

internal sealed class Connections(bool empty) : IConnectionProfileService
{
    private readonly List<ConnectionProfile> _profiles = empty ? [] : FakeData.CreateConnections();
    private Guid? _lastUsed;

    public event EventHandler? ProfilesChanged;

    public Task<IReadOnlyList<ConnectionProfile>> GetAllAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<ConnectionProfile>>(_profiles.ToArray());

    public Task<ConnectionProfile?> GetLastUsedAsync(CancellationToken ct = default) =>
        Task.FromResult(_profiles.Find(profile => profile.Id == _lastUsed)
            ?? _profiles.FirstOrDefault());

    public Task SaveAsync(ConnectionProfile profile, CancellationToken ct = default)
    {
        _profiles.RemoveAll(existing => existing.Id == profile.Id);
        _profiles.Add(profile);
        ProfilesChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        _profiles.RemoveAll(profile => profile.Id == id);
        ProfilesChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    public Task<string?> GetSecretAsync(Guid id, CancellationToken ct = default) =>
        Task.FromResult<string?>(null);

    public Task SetLastUsedAsync(Guid id, CancellationToken ct = default)
    {
        _lastUsed = id;
        return Task.CompletedTask;
    }
}
