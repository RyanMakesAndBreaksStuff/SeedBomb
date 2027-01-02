using Microsoft.Win32;

namespace SeedBomb.Services;

/// <summary>Win32 common-dialog implementation of <see cref="IFileDialogService"/>.</summary>
public sealed class FileDialogService : IFileDialogService
{
    /// <inheritdoc />
    public Task<string?> PickProfileToImportAsync()
    {
        var dlg = new OpenFileDialog
        {
            Filter = "Profile (*.profile.json)|*.profile.json|JSON (*.json)|*.json|All files|*.*",
            Title = "Import profile",
        };
        return Task.FromResult(dlg.ShowDialog() == true ? dlg.FileName : null);
    }

    /// <inheritdoc />
    public Task<string?> PickProfileExportPathAsync(string name)
    {
        var dlg = new SaveFileDialog
        {
            Filter = "Profile (*.profile.json)|*.profile.json",
            FileName = $"{name}.profile.json",
            Title = "Export profile",
        };
        return Task.FromResult(dlg.ShowDialog() == true ? dlg.FileName : null);
    }
}
