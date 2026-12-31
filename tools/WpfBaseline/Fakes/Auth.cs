using SeedBomb.Services.Auth;
using SeedBomb.Services.Connections;

namespace SeedBomb.WpfBaseline.Fakes;

internal sealed class Auth(Connections connections) : IAuthService
{
    public ConnectionProfile? ActiveProfile { get; private set; }
    public string? CurrentUserDisplayName => ActiveProfile is null ? null : FakeData.User;
    public event EventHandler? SignedOut;
    public event EventHandler? ActiveProfileChanged;

    public async Task<AuthResult> SignInAsync(nint parentHwnd, CancellationToken ct = default) =>
        await connections.GetLastUsedAsync(ct) is { } profile
            ? await SignInAsync(profile, parentHwnd, ct)
            : new AuthResult(false, null, "No connection profile.");

    public Task<AuthResult> SignInAsync(ConnectionProfile profile, nint parentHwnd, CancellationToken ct = default)
    {
        ActiveProfile = profile;
        ActiveProfileChanged?.Invoke(this, EventArgs.Empty);
        return Task.FromResult(new AuthResult(true, FakeData.User, null));
    }

    public Task<AuthResult> TryConnectAsync(ConnectionProfile profile, nint parentHwnd, CancellationToken ct = default) =>
        Task.FromResult(new AuthResult(true, FakeData.User, null));

    public Task SignOutAsync(CancellationToken ct = default)
    {
        ActiveProfile = null;
        ActiveProfileChanged?.Invoke(this, EventArgs.Empty);
        SignedOut?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    public Task ForgetProfileAsync(ConnectionProfile profile, CancellationToken ct = default) => Task.CompletedTask;

    public Task<string> GetTokenAsync(string[] scopes, CancellationToken ct = default) =>
        Task.FromException<string>(new InvalidOperationException("Baseline captures do not use tokens."));
}
