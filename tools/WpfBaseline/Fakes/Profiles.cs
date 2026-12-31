using SeedBomb.Services.Profiles;

namespace SeedBomb.WpfBaseline.Fakes;

internal sealed class Profiles(bool empty) : IProfileService
{
    private readonly Dictionary<string, Profile> _profiles = empty
        ? []
        : FakeData.CreateProfiles().ToDictionary(p => p.Name);
    private Profile? _draft;

    public Task<IReadOnlyList<string>> ListAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<string>>(_profiles.Keys.Order(StringComparer.Ordinal).ToArray());

    public Task<Profile> LoadAsync(string name, CancellationToken ct = default) => Task.FromResult(_profiles[name]);

    public Task SaveAsync(Profile profile, CancellationToken ct = default)
    {
        _profiles[profile.Name] = profile;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string name, CancellationToken ct = default)
    {
        _profiles.Remove(name);
        return Task.CompletedTask;
    }

    public async Task<Profile> DuplicateAsync(string name, string newName, CancellationToken ct = default)
    {
        var copy = (await LoadAsync(name, ct)) with { Name = newName };
        await SaveAsync(copy, ct);
        return copy;
    }

    public Task ExportAsync(string name, string destPath, CancellationToken ct = default) =>
        Task.FromException(new InvalidOperationException("Baseline captures do not export profiles."));

    public Task<(Profile? Profile, string? Error)> ImportAsync(
        string sourcePath, CancellationToken ct = default, bool allowOverwrite = false) =>
        Task.FromResult<(Profile?, string?)>((null, "Baseline captures do not import files."));

    public Task SaveDraftAsync(Profile profile, CancellationToken ct = default)
    {
        _draft = profile;
        return Task.CompletedTask;
    }

    public Task<Profile?> LoadDraftAsync(CancellationToken ct = default) =>
        Task.FromResult(_draft);

    public Task ClearDraftAsync(CancellationToken ct = default)
    {
        _draft = null;
        return Task.CompletedTask;
    }
}
