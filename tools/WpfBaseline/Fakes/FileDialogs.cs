using SeedBomb.Services;

namespace SeedBomb.WpfBaseline.Fakes;

internal sealed class FileDialogs : IFileDialogService
{
    public string? PickProfileToImport() => null;
    public string? PickProfileExportPath(string name) => null;
}
