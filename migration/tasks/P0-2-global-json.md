### Task P0-2: `global.json` exists and selects the test runner the README describes

**Author:** csharp. Commands and baseline: see `migration/MIGRATION.md`.

**Owns:** the repo's SDK pin and `dotnet test` runner selection.

**Files:**

- Create: `global.json` — SDK pin and Microsoft.Testing.Platform runner selection
- Signal: `dotnet test --solution SeedBomb.slnx -c Release --no-build` — whether `dotnet test` can run the suites at all

- [x] **Step 1: Establish the observable pre-change signal**

```powershell
dotnet build SeedBomb.slnx -c Release
Test-Path global.json
dotnet --version
dotnet test SeedBomb.slnx -c Release --no-build
```

- [x] **Step 2: Capture the current signal**

Run: the four commands in Step 1.

Expected: build `0 Error(s)`; `False`; `11.0.101`; `dotnet test` exits 1 and prints, for each test project, `Testing with VSTest target is no longer supported by Microsoft.Testing.Platform on .NET 10 SDK and later.`

- [x] **Step 3: Implement the minimum fix**

Create `global.json` (decision D-6: pin the SDK):

```json
{
  "sdk": {
    "version": "10.0.100",
    "rollForward": "latestFeature",
    "allowPrerelease": false
  },
  "test": {
    "runner": "Microsoft.Testing.Platform"
  }
}
```

- [x] **Step 4: Confirm the signal changed, and nothing else did**

Run: `dotnet --version`

Expected: `10.0.405` (with the `sdk` object; otherwise still `11.0.101`).

Run: `dotnet build SeedBomb.slnx -c Release`

Expected: `0 Warning(s)`, `0 Error(s)`. A new warning-as-error from the SDK change stops the task; report the diagnostic to the lead, do not suppress it.

Run: `dotnet test --solution SeedBomb.slnx -c Release --no-build`

Expected: no "VSTest target is no longer supported" line, and a non-zero test count for each of the four projects. `dotnet test` stays informational; it is not a gate.

Run: WPF, then CORE, then INTEG.

Expected: `Total: 521`, `Total: 332`, `Total: 12`, each with `Failed: 0`.

- [x] **Step 5: Commit the coherent change**

```bash
git add global.json
git commit -m "Restore global.json with the MTP test runner"
```
