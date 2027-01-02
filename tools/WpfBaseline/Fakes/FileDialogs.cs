using SeedBomb.Services;

namespace SeedBomb.WpfBaseline.Fakes;

internal sealed class FileDialogs : IFileDialogService
{
    public Task<string?> PickProfileToImportAsync() => Task.FromResult<string?>(null);
    public Task<string?> PickProfileExportPathAsync(string name) => Task.FromResult<string?>(null);
}
