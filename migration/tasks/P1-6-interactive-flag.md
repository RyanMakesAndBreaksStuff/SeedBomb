### Task P1-6: Sign-in takes an explicit `interactive` flag; a zero window handle no longer means "silent"

**Authors:** tests (Step 1, and the `tools/WpfBaseline` edits in Step 3), csharp (the rest of Step 3). **Ryan reviews the diff before the commit.** Commands and rules: see `migration/MIGRATION.md`. Needs decision D-1.

**Owns:** the `IAuthService` sign-in signatures, the meaning of `interactive`, and moving `IAuthService` and `ProfileAuthService` to `SeedBomb.App`.

**Files:**

- Move: `src/SeedBomb.Wpf/Services/Auth/IAuthService.cs`, `ProfileAuthService.cs` to `src/SeedBomb.App/Services/Auth/`
- Move: `src/SeedBomb.Wpf.Tests/ProfileAuthServiceTests.cs` to `src/SeedBomb.App.Tests/`
- Modify: `src/SeedBomb.App/SeedBomb.App.csproj` — MSAL package references
- Modify: `IAuthService.cs:11-12, 20-24, 30, 38-42`; `ProfileAuthService.cs:147, 154, 163, 172, 181, 187, 207, 211, 333, 354, 362, 616-620`
- Modify: `src/SeedBomb.Wpf/App.xaml.cs:67, 77`; `ViewModels/ConnectionManagerViewModel.cs:208, 387`
- Modify: `tools/WpfBaseline/Fakes/Auth.cs:13, 15, 18, 25`; `tools/WpfBaseline/Captures.cs:96` — not in `SeedBomb.slnx`, so BUILD does not catch them
- Modify: test files listed under "Mechanical test edits"
- Signal: three new tests in `ProfileAuthServiceTests.cs`

`ProfileAuthService` depends on `JsonConnectionProfileService` only through `IConnectionProfileService` (already in App). If the build shows a reference to a type still in Wpf, stop and report it; do not move further files in this task.

- [ ] **Step 1: Establish the observable pre-change signal**

Add to `src/SeedBomb.Wpf.Tests/ProfileAuthServiceTests.cs` (before it moves), reusing the arrangement of the existing interactive test `Cancellation_DuringPostCommitPersistence_StillReturnsSuccess` at `:588-641` (`AcquireInteractiveOverride` at `:623`, an OAuth profile with no `HomeAccountId`):

```csharp
    [Fact]
    public async Task Interactive_sign_in_prompts_even_with_no_window_handle()
    {
        // Arrange exactly as the test at :588, then:
        var prompted = 0;
        service.AcquireInteractiveOverride = (_, _, hwnd, _) =>
        {
            prompted++;
            Assert.Equal(nint.Zero, hwnd);
            return Task.FromResult(FakeResult());
        };
        var result = await service.SignInAsync(profile, interactive: true, ct: TestContext.Current.CancellationToken);
        Assert.Equal(1, prompted);
        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task Silent_sign_in_never_prompts_even_with_a_window_handle_when_no_account_is_cached()
    {
        var prompted = 0;
        service.AcquireInteractiveOverride = (_, _, _, _) => { prompted++; return Task.FromResult(FakeResult()); };
        var result = await service.SignInAsync(profile, interactive: false, new nint(1), TestContext.Current.CancellationToken);
        Assert.Equal(0, prompted);
        Assert.False(result.Succeeded);
        Assert.Equal("No cached session. Please sign in.", result.Error);
    }

    [Fact]
    public async Task Silent_sign_in_never_prompts_when_the_cached_session_needs_ui()
    {
        // Profile has a HomeAccountId and AcquireSilentOverride throws MsalUiRequiredException.
        var prompted = 0;
        service.AcquireInteractiveOverride = (_, _, _, _) => { prompted++; return Task.FromResult(FakeResult()); };
        var result = await service.SignInAsync(profile, interactive: false, new nint(1), TestContext.Current.CancellationToken);
        Assert.Equal(0, prompted);
        Assert.Equal("Session expired. Please sign in again.", result.Error);
    }
```

`service`, `profile` and `FakeResult()` stand for the local arrangement the neighbouring tests already build; the tests agent writes them out in full in each method using the same helpers as `:588-641` and `:551-569`, and uses the `AuthResult` member names declared in `Services/Auth/AuthResult.cs`.

- [ ] **Step 2: Capture the current signal**

Run: `dotnet build src/SeedBomb.Wpf.Tests/SeedBomb.Wpf.Tests.csproj -c Release`

Expected: fails with `error CS1739: The best overload for 'SignInAsync' does not have a parameter named 'interactive'`.

- [ ] **Step 3: Implement the minimum fix**

**3a. Move** (`git mv`) the three files named under **Files**. Add to `src/SeedBomb.App/SeedBomb.App.csproj` beside `CommunityToolkit.Mvvm` (both already have central versions; without direct references App binds to the transitive MSAL 4.84.2):

```xml
    <PackageReference Include="Microsoft.Identity.Client" />
    <PackageReference Include="Microsoft.Identity.Client.Extensions.Msal" />
```

**3b. Signatures** (`IAuthService.cs`, mirrored in `ProfileAuthService.cs`):

```csharp
    /// <summary>Signs in with the last-used profile.</summary>
    /// <param name="interactive">
    /// True allows a sign-in prompt. False is silent only: a missing or expired session comes back
    /// as a failed <see cref="AuthResult"/>.
    /// </param>
    /// <param name="parentHwnd">Optional native window to parent the prompt to. Zero means none; it never changes whether a prompt is shown. Ignored when MSAL uses the system browser, which is the default on .NET.</param>
    /// <param name="ct">Cancellation token.</param>
    Task<AuthResult> SignInAsync(bool interactive, nint parentHwnd = 0, CancellationToken ct = default);

    Task<AuthResult> SignInAsync(ConnectionProfile profile, bool interactive, nint parentHwnd = 0, CancellationToken ct = default);

    Task<AuthResult> TryConnectAsync(ConnectionProfile profile, bool interactive, nint parentHwnd = 0, CancellationToken ct = default);
```

The two other overloads get the same three `<param>` texts. Remove the "`nint.Zero` = silent" wording at `:22` and `:40` and fix the crefs at `:11-12`.

**3c. `ProfileAuthService.cs`.** Thread `bool interactive` through `SignInAsync` (`:163, :181`), `TryConnectAsync` (`:147`), `AuthenticateCoreAsync` (`:206`) and `SignInOAuthAsync` (`:332`), ahead of `parentHwnd` in each. The two deciding branches:

```csharp
            // :354
            if (!interactive)
                return Failed("No cached session. Please sign in.");

            // :362
            if (!interactive)
                return Failed("Session expired. Please sign in again.");
```

`AcquireInteractiveAsync` (`:616-620`) keeps the override's shape and only parents the prompt when there is a window:

```csharp
    private Task<AuthenticationResult> AcquireInteractiveAsync(
        IPublicClientApplication pca, string[] scopes, nint parentHwnd, CancellationToken ct)
    {
        if (AcquireInteractiveOverride is { } acquire)
            return acquire(pca, scopes, parentHwnd, ct);
        var request = pca.AcquireTokenInteractive(scopes);
        if (parentHwnd != nint.Zero)
            request = request.WithParentActivityOrWindow(parentHwnd);
        return request.ExecuteAsync(ct);
    }
```

Client-secret and certificate sign-in (`SignInAppOnlyAsync`, `:413-447`) ignore both arguments, as today.

**3d. Callers.**

```csharp
// App.xaml.cs:67 comment: "Silent only: interactive: false never shows a prompt."
// App.xaml.cs:77
                result = await auth.SignInAsync(interactive: false);

// ConnectionManagerViewModel.cs:208
    await _authService.SignInAsync(profile, interactive: true, ParentHwnd)
// ConnectionManagerViewModel.cs:387
    await _authService.TryConnectAsync(EditingProfile, interactive: true, ParentHwnd)

// tools/WpfBaseline/Captures.cs:96 (silent, as at startup)
        var result = Renderer.Complete(auth.SignInAsync(interactive: false));

// tools/WpfBaseline/Fakes/Auth.cs:13, 15, 18, 25 (bodies otherwise unchanged)
    public async Task<AuthResult> SignInAsync(bool interactive, nint parentHwnd = 0, CancellationToken ct = default) =>
            ? await SignInAsync(profile, interactive, parentHwnd, ct)
    public Task<AuthResult> SignInAsync(ConnectionProfile profile, bool interactive, nint parentHwnd = 0, CancellationToken ct = default)
    public Task<AuthResult> TryConnectAsync(ConnectionProfile profile, bool interactive, nint parentHwnd = 0, CancellationToken ct = default) =>
```

Keep each call's existing result handling and token argument exactly; only the argument list changes. Behaviour change, intended: a sign-in requested before `MainWindow` has loaded (handle still zero) now prompts instead of silently failing. MSAL cannot detect a closed browser tab, so an abandoned system-browser sign-in never completes; Phase 2 must pass a cancellable or timed token here.

**Mechanical test edits** (D-1; insert the flag, change nothing else):

| Files and lines | Edit |
| --- | --- |
| `ProfileAuthServiceTests.cs:123, 410, 492, 513, 551, 569, 602, 633`; `ConnectionStoreRecoveryTests.cs:53, 134` | `SignInAsync(nint.Zero, ...)` becomes `SignInAsync(interactive: false, ct: ...)` (and the profile overload likewise) |
| `ProfileAuthServiceTests.cs:635` | `SignInAsync(profile, new nint(1), ...)` becomes `SignInAsync(profile, interactive: true, new nint(1), ...)` |
| `ConnectionManagerViewModelTests.cs:30, 64-66, 116-117, 142, 491, 648` (Moq setups and callbacks) | add `true` (or `It.IsAny<bool>()` where the handle was `It.IsAny<nint>()`) as the argument before the handle; callback type lists gain `bool` |
| `ConnectionManagerViewModelTests.cs:50-52, 53, 129, 459` (Moq `Verify`) | add `true` before the handle argument. The handle values `42` and `4242` and every `Times` stay |
| `MutableAuth` fakes: `ConnectionManagerViewModelTests.cs:958, 961, 966`; `SettingsViewModelTests.cs:281, 284, 287`; `RunViewModelTests.cs:1114, 1117, 1120` | method signatures match the interface |

- [ ] **Step 4: Confirm the signal changed, and nothing else did**

Run: APP with `-- -class "SeedBomb.Wpf.Tests.ProfileAuthServiceTests"`

Expected: `Total: 35, ... Failed: 0` (32 moved + 3 new).

Run: `git grep -n "nint.Zero" -- src/SeedBomb.App/Services/Auth src/SeedBomb.Wpf/App.xaml.cs`

Expected: only the `parentHwnd != nint.Zero` line in `AcquireInteractiveAsync`.

Run: BUILD, TOOL, WPF, APP.

Expected: `0 Error(s)` from both builds; `SeedBomb.Wpf.Tests  Total: 418` (450 - 32); `SeedBomb.App.Tests  Total: 141` (106 + 32 + 3); `Failed: 0`.

Review gate: the lead sends Ryan `git diff --stat` and the full diff of `IAuthService.cs`, `ProfileAuthService.cs`, `App.xaml.cs` and `ConnectionManagerViewModel.cs`. Ryan then checks by hand, against SeedBombProving with an OAuth profile: cold start with a cached session signs in with no prompt; cold start after "Sign out" shows the sign-in overlay with no prompt; the overlay's button prompts.

- [ ] **Step 5: Commit the coherent change**

Only after Ryan approves:

```bash
git add src/SeedBomb.App src/SeedBomb.App.Tests src/SeedBomb.Wpf src/SeedBomb.Wpf.Tests tools/WpfBaseline
git commit -m "Give sign-in an explicit interactive flag"
```
