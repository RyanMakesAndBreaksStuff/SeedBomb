using SeedBomb.Services.About;

namespace SeedBomb.WpfBaseline.Fakes;

internal sealed class UriLauncher : IUriLauncher
{
    public bool CanOpen(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    public bool TryOpen(string? url, out string error)
    {
        error = "Baseline captures do not open links.";
        return false;
    }
}
