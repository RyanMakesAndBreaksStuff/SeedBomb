### Task P1-7: Client secrets and sign-in tokens use one secure store per OS, and never reach disk without one

**Authors:** tests (Step 1), csharp (`ISecretStore.cs` and `KeyringIdentity.cs` before Step 2, then the rest of Step 3). **Ryan reviews the diff before the commit.** Commands and rules: see `migration/MIGRATION.md`. Decisions: D-1 (type-only test edits), D-3 (Linux runs in WSL; macOS runs wait for Ryan's CI matrix and are recorded as not run until then), D-5 (in-memory token sharing approved).

**Owns:** `ISecretStore`, `SecretStoreState`, `SecretStoreWarning`, `KeyringClassifier`, the two stores (`DpapiSecretStore`, `KeyringSecretStore`), `SecretStoreFactory`, the keyring identity values, the token-cache settings for macOS and Linux, the missing-keyring warning texts, and moving `JsonConnectionProfileService` to `SeedBomb.App`.

**Invariants (each has a test in Step 1):**

1. On Windows, `connections.json` is byte-identical to today for the same input: DPAPI, UTF-8, null entropy, `CurrentUser`, base64, field `EncryptedClientSecret`.
2. Off Windows, `EncryptedClientSecret` holds only the marker `os-keyring:v1` or `null`. Never a secret, never an encoding of one.
3. When the keyring is not `Working`, nothing secret is written to disk or to the keyring; the secret lives in memory until exit.
4. No secret or token appears in any log line or exception message this task adds.
5. `WithUnprotectedFile` and `WithLinuxUnprotectedFile` are never called.

**Files:**

- Create: `src/SeedBomb.App/Services/Secrets/ISecretStore.cs` — contract, state, warning texts
- Create: `src/SeedBomb.App/Services/Secrets/DpapiSecretStore.cs` — Windows
- Create: `src/SeedBomb.App/Services/Secrets/KeyringSecretStore.cs` — macOS Keychain and Linux keyring over MSAL `Storage`, with the in-memory fallback
- Create: `src/SeedBomb.App/Services/Secrets/KeyringIdentity.cs` — the fixed names below
- Create: `src/SeedBomb.App/Services/Secrets/KeyringClassifier.cs` — maps a keyring exception to a `SecretStoreState`
- Create: `src/SeedBomb.App/Services/Secrets/SecretStoreFactory.cs` — picks by OS
- Move: `src/SeedBomb.Wpf/Services/Connections/JsonConnectionProfileService.cs` to `src/SeedBomb.App/Services/Connections/`
- Modify: that file `:30-39, 51, 55-75, 78-95, 101-103, 111, 189-223, 304-327`
- Modify: `src/SeedBomb.App/Services/Auth/ProfileAuthService.cs:69-78, 93-106, 108-144, 426-427`
- Modify: `src/SeedBomb.App/Services/Diagnostics/AppPaths.cs:9`
- Modify: `src/SeedBomb.App/Services/Connections/IConnectionProfileService.cs:24-28` (DPAPI wording), `src/SeedBomb.Wpf/Views/Pages/ConnectionsPage.xaml:282` (same), `src/SeedBomb.Wpf/App.xaml.cs:223`
- Modify: `src/SeedBomb.Wpf/ViewModels/ConnectionManagerViewModel.cs`, `MainWindowViewModel.cs` — expose the warning
- Modify: `src/SeedBomb.Wpf/Views/Pages/ConnectionsPage.xaml`, `Views/Windows/MainWindow.xaml` — show it
- Create: `src/SeedBomb.App.Tests/Secrets/*.cs` (Step 1); `src/SeedBomb.App.Tests/Fixtures/connections.v2.0.1.json`
- Modify: `src/SeedBomb.App.Tests/SeedBomb.App.Tests.csproj` — copy the fixture to the output folder
- Move: `src/SeedBomb.Wpf.Tests/LegacyAuthTypeCoercionTests.cs` to `src/SeedBomb.App.Tests/`
- Signal: `src/SeedBomb.App.Tests/Secrets/`

- [ ] **Step 1: Establish the observable pre-change signal**

Tests agent creates, in `src/SeedBomb.App.Tests/Secrets/` (25 tests):

| File | Tests | Runs on |
| --- | --- | --- |
| `KeyringProofTests.cs` | `Storage_round_trips_a_client_secret`, `Two_profiles_do_not_read_each_others_secret`, `Clear_removes_the_secret`, `Token_cache_and_secret_entries_do_not_collide` — real MSAL `Storage` built from `KeyringIdentity`, using a random GUID profile id and a fake value `not-a-real-secret-<guid>`; each test clears its entry in `finally` | macOS and Linux only: `Assert.SkipWhen(OperatingSystem.IsWindows(), "Keychain/keyring only")` |
| `DpapiSecretStoreTests.cs` | `Save_returns_base64_that_Read_decrypts`, `Read_of_garbage_returns_null`, `Fixture_blob_from_v2_0_1_still_decrypts` is **not possible** (DPAPI blobs are per user), so instead `Blob_layout_is_utf8_null_entropy_current_user`: unprotect `SaveAsync`'s output directly with `ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser)` and compare | Windows only: `[SupportedOSPlatform("windows")]` on the `DpapiSecretStoreTests` class (without it the build fails with CA1416, because `SkipUnless` is not a platform guard) and `Assert.SkipUnless(OperatingSystem.IsWindows(), ...)` in each test |
| `ConnectionsFileFormatTests.cs` | `Saving_a_profile_writes_the_v2_0_1_shape`: save the fixture's profile through `JsonConnectionProfileService` with a fake `ISecretStore` whose `SaveAsync` returns `"RkFLRS1OT1QtQS1SRUFMLUJMT0I="`, and assert the file text equals `Fixtures/connections.v2.0.1.json` after `.ReplaceLineEndings()` on both sides (indented JSON uses the OS newline, and git may check the fixture out with either). `Existing_file_loads_unchanged`: load the fixture, save with a `null` secret, assert the text did not change, compared the same way | all |
| `SecretStoreFallbackTests.cs` | with a fake keyring backend in each state: `Missing_keyring_keeps_the_secret_in_memory_and_persists_null`, `Locked_keyring_does_the_same`, `Working_keyring_persists_only_the_marker`, `Nothing_secret_reaches_connections_json` (file text contains neither the secret nor its base64), `Nothing_secret_reaches_the_log` (a capturing `ILogger` sees neither), `Status_is_probed_once_and_again_only_on_Retry`, `Clearing_a_secret_deletes_it_and_null_keeps_it`, `A_marker_read_on_Windows_is_not_saved` | all |
| `KeyringClassifierTests.cs` | `DllNotFound_anywhere_in_the_chain_is_Missing`, `Secret_domain_code_2_is_Locked`, `Other_domain_code_2_is_Unavailable`, `Unparseable_message_is_Unavailable`, each from a constructed exception chain | all |
| `TokenCachePropertiesTests.cs` | `User_and_app_caches_use_distinct_keyring_attributes_and_keychain_accounts`, `Neither_cache_enables_an_unprotected_fallback` (`UseLinuxUnencryptedFallback` and `UseUnencryptedFallback` are false) | all |
| `AppPathsRootTests.cs` | `Root_is_an_absolute_path` | all |
| `NoKeyringSessionTests.cs` | `No_keyring_session_reports_Missing_or_Unavailable_and_writes_no_secret`: save `not-a-real-secret-<guid>` through the real `KeyringSecretStore`, assert the state is `Missing` or `Unavailable`, `SaveAsync` returned `null`, and no file under `AppPaths.Root` contains the value | Linux with no keyring only: `Assert.SkipUnless(OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS") == "unix:path=/nonexistent", "Linux session without a keyring only")` |

`Fixtures/connections.v2.0.1.json` is the on-disk shape below, written with `WriteIndented` and the default encoder (so `+` in base64 would appear as `\u002B`), `CopyToOutputDirectory=PreserveNewest`:

```json
{
  "LastUsedId": "11111111-1111-1111-1111-111111111111",
  "Profiles": [
    {
      "Id": "11111111-1111-1111-1111-111111111111",
      "Name": "Contoso Dev",
      "EnvironmentUrl": "https://contoso.crm.dynamics.com",
      "EnvironmentType": "Development",
      "AuthType": "ClientSecret",
      "ClientId": "22222222-2222-2222-2222-222222222222",
      "TenantId": "33333333-3333-3333-3333-333333333333",
      "EncryptedClientSecret": "RkFLRS1OT1QtQS1SRUFMLUJMT0I=",
      "CertificateThumbprint": null,
      "HomeAccountId": null
    }
  ]
}
```

Before any production change, the tests agent first generates this fixture from **today's** code (save that profile with the real service into a temp folder, then replace the DPAPI blob with the fake base64) and confirms the property order and null handling match. That file, not this listing, is the authority if they differ.

Then the csharp agent creates `ISecretStore.cs` (Step 3a) and `KeyringIdentity.cs` (Step 3b), which the Step 2 proof needs. Do not start the rest of Step 3 yet.

- [ ] **Step 2: Capture the current signal**

Run: `dotnet build src/SeedBomb.App.Tests/SeedBomb.App.Tests.csproj -c Release`

Expected: fails with `error CS0246` for `DpapiSecretStore` and `KeyringSecretStore`.

Prepare WSL first (once): install `libsecret-1-0`, `gnome-keyring`, `seahorse` and `libsecret-tools`; in `seahorse`, create a password keyring named `login`; run `wsl --shutdown`, reopen WSL and unlock that keyring. Confirm that `secret-tool store` saves a dummy value and `secret-tool lookup` prints it back before running the proof.

Run on Linux and on macOS (D-3), with only `KeyringProofTests.cs` and `KeyringIdentity.cs` compiled in: APP with `-- -class "SeedBomb.App.Tests.Secrets.KeyringProofTests"`

Expected: `Total: 4, ... Failed: 0` on a desktop session with an unlocked keyring. **This is the roadmap's proof that MSAL `Storage` can hold client secrets. If any of the four fails on either OS, stop the task and report to Ryan: the design below is not valid.** A failure on WSL without the setup above is an environment failure, not a design failure: finish the setup and run again. macOS (decision D-9): until Ryan's CI matrix exists, record the macOS run as not run and continue to Step 3 on the Linux result. The macOS proof blocks the Phase 1 exit; if it fails there, this task is reopened.

- [ ] **Step 3: Implement the minimum fix**

**3a. Contract** — `src/SeedBomb.App/Services/Secrets/ISecretStore.cs` (created before Step 2):

```csharp
namespace SeedBomb.Services.Secrets;

/// <summary>Whether this computer can keep secrets between sessions.</summary>
public enum SecretStoreState
{
    /// <summary>Secrets are saved in the OS store.</summary>
    Working,
    /// <summary>No OS secret store was found.</summary>
    Missing,
    /// <summary>The OS secret store exists but is locked.</summary>
    Locked,
    /// <summary>The OS secret store failed for another reason.</summary>
    Unavailable,
}

/// <summary>Stores client secrets. Never writes a secret anywhere but the OS secure store.</summary>
public interface ISecretStore
{
    /// <summary>Current state. Probed once, then cached until <see cref="RetryAsync"/>.</summary>
    Task<SecretStoreState> GetStateAsync(CancellationToken ct = default);

    /// <summary>Probes the OS store again after the user fixed or unlocked it.</summary>
    Task<SecretStoreState> RetryAsync(CancellationToken ct = default);

    /// <summary>
    /// Saves <paramref name="secret"/> for a profile and returns the value to persist in
    /// <c>EncryptedClientSecret</c>: a DPAPI blob on Windows, a non-secret marker when the OS store
    /// holds it, or <see langword="null"/> when it is held in memory for this session only.
    /// </summary>
    Task<string?> SaveAsync(Guid profileId, string secret, CancellationToken ct = default);

    /// <summary>Returns the secret for a profile, or <see langword="null"/> when none is available.</summary>
    /// <param name="profileId">Profile id.</param>
    /// <param name="persisted">The profile's <c>EncryptedClientSecret</c> value.</param>
    /// <param name="ct">Cancellation token.</param>
    Task<string?> ReadAsync(Guid profileId, string? persisted, CancellationToken ct = default);

    /// <summary>True when a secret is available for the profile without asking the user. Never probes the OS store.</summary>
    bool HasSecret(Guid profileId, string? persisted);

    /// <summary>Removes the profile's secret from the OS store and from memory. Never throws.</summary>
    Task DeleteAsync(Guid profileId, CancellationToken ct = default);
}

/// <summary>User-facing copy for a store that is not <see cref="SecretStoreState.Working"/>.</summary>
public static class SecretStoreWarning
{
    /// <summary>Warning heading.</summary>
    public const string Title = "SeedBomb can’t save your client secret on this computer";

    /// <summary>Remedy line.</summary>
    public static string Fix => OperatingSystem.IsMacOS()
        ? "To fix this, unlock your login keychain in Keychain Access, then try again."
        : "To fix this, install and unlock a keyring such as GNOME Keyring, then restart SeedBomb.";

    /// <summary>Body for the Connections page.</summary>
    public static string SecretBody(SecretStoreState state) =>
        $"SeedBomb stores secrets in your system keyring, and {Reason(state)}. You can still connect, but you’ll need to enter the secret each time you start SeedBomb. Nothing is saved to disk.";

    /// <summary>Body for the sign-in overlay.</summary>
    public static string SignInBody(SecretStoreState state) =>
        $"SeedBomb stores secrets in your system keyring, and {Reason(state)}. You’ll need to sign in each time you start SeedBomb. Nothing is saved to disk.";

    /// <summary>True when "Try again" should be offered.</summary>
    public static bool OffersRetry(SecretStoreState state) =>
        state is SecretStoreState.Locked or SecretStoreState.Unavailable;

    private static string Reason(SecretStoreState state) => state switch
    {
        SecretStoreState.Locked => "it’s locked",
        SecretStoreState.Unavailable => "it couldn’t use it",
        _ => "it couldn’t find one",
    };
}
```

**3b. Fixed names** — `KeyringIdentity.cs` (created before Step 2): schema `com.seedbomb.app`; collection `MsalCacheHelper.LinuxKeyRingDefaultCollection`; attribute 1 always `("Product", "SeedBomb")`; attribute 2 and the Keychain account are `("Item", X)` with `X` = `user-token-cache`, `app-token-cache`, or `client-secret:{profileId:D}`; Keychain service `SeedBomb`; labels `SeedBomb user sign-in`, `SeedBomb app sign-in`, `SeedBomb client secret`. The values `"test"`/`"test"` are reserved by MSAL's `VerifyPersistence` and must never be used.

**3c. Stores.**

- `DpapiSecretStore` (`[SupportedOSPlatform("windows")]`): `SaveAsync` and `ReadAsync` are `EncryptString` and `DecryptString` from `JsonConnectionProfileService.cs:304-327` moved verbatim, including the `CryptographicException or FormatException` catch. State is always `Working`. `DeleteAsync` does nothing. `HasSecret` is `!string.IsNullOrEmpty(persisted)`.
- `KeyringSecretStore`: one MSAL `Storage` per profile, built from `KeyringIdentity` with both `WithMacKeyChain` and `WithLinuxKeyring`, cache file name `secret-{profileId:N}.marker` under `AppPaths.Root` (MSAL touches an empty file there; it holds nothing). All `Storage` calls run inside `Task.Run`: libsecret is synchronous and may block on an unlock prompt.
  - Probe: `Storage.VerifyPersistence()`, classified by `KeyringClassifier`; result cached; `RetryAsync` re-probes.
  - `Working`: `SaveAsync` writes UTF-8 bytes and returns `os-keyring:v1`. `ReadAsync` returns the stored text only when `persisted == "os-keyring:v1"`.
  - Any other state: `SaveAsync` puts the secret in a private `ConcurrentDictionary<Guid, string>` and returns `null`; `ReadAsync` reads that dictionary.
  - `HasSecret` never probes. It returns true if the in-memory dictionary has the profile, or if `persisted` is `os-keyring:v1` and the cached state is `Working` or not yet probed.
  - A failure during a `Working` save or read logs `state` and the exception **type name** only, flips the cached state, and falls back to memory.
- `KeyringClassifier.Classify(Exception)`: `DllNotFoundException` anywhere in the chain is `Missing`. Otherwise parse `domain:'<n>' code:'<n>'` from the innermost message; code `2` with a domain equal to `secret_error_get_quark()` (P/Invoke into `libsecret-1.so.0`, guarded by `OperatingSystem.IsLinux()`, itself wrapped so a failure yields `Unavailable`) is `Locked`. Everything else is `Unavailable`. The quark comes through an `internal Classify(Exception, Func<uint?> secretErrorQuark)` seam, so `KeyringClassifierTests` supply it and run on every OS. The parse depends on MSAL 4.92.0 message text: `KeyringClassifierTests` pins it, and a package upgrade must rerun `KeyringProofTests`.
- `SecretStoreFactory.Create(ILoggerFactory)`: `OperatingSystem.IsWindows()` gives `DpapiSecretStore`, otherwise `KeyringSecretStore`. `App.xaml.cs:223` registers `sc.AddSingleton<ISecretStore>(sp => SecretStoreFactory.Create(sp.GetRequiredService<ILoggerFactory>()));`.

**3d. `JsonConnectionProfileService`.** Constructors gain an `ISecretStore`. The public one takes it from DI. The test seam becomes `internal JsonConnectionProfileService(string storageDirectory, ISecretStore? secrets = null)`, where `null` means the factory default: `SecretStoreFactory.Create(NullLoggerFactory.Instance)`. `ProfileAuthService` (3e) and `ConnectionManagerViewModel` (3g) gain the same trailing optional parameter, `ISecretStore? secrets = null`, with the same meaning; DI passes the registered singleton to all three. No existing test line changes.

`JsonOpts`, `StoreDto`, `ProfileDto`, load, quarantine, persist and legacy coercion do not change. The three secret sites change:

| Line | Today | Becomes |
| --- | --- | --- |
| `:111` | `DecryptString(dto.EncryptedClientSecret)` | `await _secrets.ReadAsync(dto.Id, dto.EncryptedClientSecret, ct)` |
| `:200-202` | `null` keeps the stored value, else `EncryptString(p.ClientSecret)` | `null` keeps it; `""` calls `DeleteAsync` after the JSON write and stores `null`; otherwise `await _secrets.SaveAsync(p.Id, p.ClientSecret, ct)` |
| `:220` | `!string.IsNullOrEmpty(d.EncryptedClientSecret)` | `_secrets.HasSecret(d.Id, d.EncryptedClientSecret)` |

Deleting a profile writes the JSON first, then calls `DeleteAsync`. The error text prefix `Re-enter the client secret` (`ConnectionStoreRecoveryTests.cs:137`) does not change.

**3e. Token cache** (`ProfileAuthService.cs:93-106`):

```csharp
    internal static StorageCreationProperties CreateUserCacheProperties() =>
        KeyringIdentity.Apply(
            new StorageCreationPropertiesBuilder("msal_user_cache.bin", AppPaths.Root), "user-token-cache").Build();

    internal static StorageCreationProperties CreateAppCacheProperties() =>
        KeyringIdentity.Apply(
            new StorageCreationPropertiesBuilder("msal_app_cache.bin", AppPaths.Root), "app-token-cache").Build();
```

`KeyringIdentity.Apply` adds `WithMacKeyChain` and `WithLinuxKeyring`; `Storage.Create` ignores both on Windows, so the Windows cache files are unchanged. `GetUserCacheHelperAsync` and `GetAppCacheHelperAsync` (`:108-144`) first check `ISecretStore.GetStateAsync()`; unless `Working` they return `null` without creating a helper (no repeated unlock prompts). On Linux and macOS they also call `helper.VerifyPersistence()` once and treat a failure as not working. With no helper and D-5 approved, the service registers `SetBeforeAccess`/`SetAfterAccess` on each client's token cache against two private `byte[]` buffers (user, app) so a Test connection sign-in carries to Connect within the session. Nothing is written to disk.

**3f. `AppPaths.cs:9`:** off Windows use `Environment.GetFolderPath(SpecialFolder.LocalApplicationData, SpecialFolderOption.Create)`, so `Root` is never relative to the working directory. Windows keeps the current call.

**3g. Warning UI.** `ConnectionManagerViewModel` gains `SecretStoreState SecretStoreState`, `bool ShowSecretWarning` (state is not `Working` and the user has not dismissed it this session), `DismissSecretWarningCommand`, `RetrySecretStoreCommand`. `MainWindowViewModel` exposes the same state, read from the `ConnectionManagerViewModel` it already holds (no new constructor parameter), for the sign-in overlay with `SecretStoreWarning.SignInBody`. `ConnectionsPage.xaml` shows a `ui:InfoBar` (`Severity="Warning"`, `IsClosable="True"`) above the client-secret editor with `SecretStoreWarning.Title`, `SecretBody(state)`, `Fix`, and a "Try again" button visible when `OffersRetry`. `MainWindow.xaml` shows the same bar inside the sign-in overlay. On Windows the state is always `Working`, so neither bar is ever visible and the WPF baselines do not change.

- [ ] **Step 4: Confirm the signal changed, and nothing else did**

Run (Windows): APP with `-- -namespace "SeedBomb.App.Tests.Secrets"` (One namespace)

Expected: `Total: 25, ... Failed: 0, Skipped: 5`: `KeyringProofTests` (4) and `NoKeyringSessionTests` (1).

Run (Linux, then macOS; D-3): the same command.

Expected: `Total: 25, ... Failed: 0, Skipped: 4`: `DpapiSecretStoreTests` (3) and `NoKeyringSessionTests` (1); `KeyringProofTests` pass on a session with an unlocked keyring.

Run (Linux, no keyring): `export DBUS_SESSION_BUS_ADDRESS=unix:path=/nonexistent` in a new shell, then APP with `-- -class "SeedBomb.App.Tests.Secrets.NoKeyringSessionTests"`. Do not use `dbus-run-session` for this: a new bus can start the installed `gnome-keyring` on demand.

Expected: `Total: 1, ... Failed: 0, Skipped: 0`, and `grep -r "not-a-real-secret" ~/.local/share/SeedBomb` prints nothing.

Run: `git grep -nE "WithUnprotectedFile|WithLinuxUnprotectedFile" -- src`

Expected: no output.

Run: `git grep -n "ProtectedData" -- src/SeedBomb.App`

Expected: only `Services/Secrets/DpapiSecretStore.cs`.

Run: BUILD (Windows), WPF, APP.

Expected: `0 Error(s)` (no CA1416: DPAPI is behind `SupportedOSPlatform`); WPF and APP `Failed: 0`; `SeedBomb.Wpf.Tests  Total: 405` (418 - 13 moved with `LegacyAuthTypeCoercionTests.cs`); `SeedBomb.App.Tests  Total: 179` (141 + 13 + 25), `Skipped: 5`. The sum is **584** (559 from P1-6 + 25); record both totals in the commit body.

Review gate: the lead sends Ryan the full diff of `Services/Secrets/`, `JsonConnectionProfileService.cs`, `ProfileAuthService.cs` and `AppPaths.cs`. Ryan checks on Windows that an existing `%LOCALAPPDATA%\SeedBomb\connections.json` with a client-secret profile still connects without re-entering the secret, and that the file's bytes are unchanged after opening and closing the app (`Get-FileHash` before and after).

- [ ] **Step 5: Commit the coherent change**

Only after Ryan approves:

```bash
git add src/SeedBomb.App src/SeedBomb.App.Tests src/SeedBomb.Wpf src/SeedBomb.Wpf.Tests
git commit -m "Store secrets and tokens per OS and warn when no keyring is available"
```
