using SeedBomb.Services.Settings;

namespace SeedBomb.WpfBaseline.Fakes;

internal sealed class Settings(AppSettings settings) : ISettingsService
{
    public Task<AppSettings> LoadAsync(CancellationToken ct = default) => Task.FromResult(settings);

    public Task SaveAsync(AppSettings value, CancellationToken ct = default)
    {
        settings = value;
        return Task.CompletedTask;
    }
}
