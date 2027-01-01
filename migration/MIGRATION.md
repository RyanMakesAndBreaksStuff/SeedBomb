# SeedBomb WPF to Avalonia: Phase 0 and Phase 1 Implementation Plan

**Goal:** Extract a UI-framework-free `SeedBomb.App` library from `SeedBomb.Wpf` while the WPF app keeps shipping, with a recorded test and screenshot baseline to port against.

**Architecture:** `SeedBomb.App` (`net10.0`, root namespace `SeedBomb`) owns view models, stores, sign-in, the secret stores behind `ISecretStore`, and the interfaces a front end implements (`IDialogService`, `INotifier`, `IAppNavigator`, `IUiDispatcher`, `IAppTheme`, `IFileDialogService`, `IAboutDialogService`, `ILookupRecordPicker`). View models implement `IPageLifecycle`; the front end calls it when a page is shown or left. `SeedBomb.Wpf` keeps views, WPF-UI adapters for those interfaces, theming and the tray. `SeedBomb.Core` and `SeedBomb.Bulk` are not touched.

**Tech stack:** .NET 10, C# 14, WPF + WPF-UI 4.3.0, CommunityToolkit.Mvvm 8.4.2, MSAL 4.92.0 (+ `Extensions.Msal`), xunit.v3 4.0.0, Moq 4.20.72.

**Scope:** Roadmap tasks P0-2 to P0-5, P0-6 (added Dec 31, 2026) and P1-1 to P1-8. One file per task in `migration/tasks/`. This file owns the loop, stop rules, baseline numbers, commands and decisions; task files reference it.

**Out of scope:** P0-1 (live smoke and merge, owner: Ryan). Phases 2 to 5. Any edit to `src/SeedBomb.Core`, `src/SeedBomb.Bulk` or their test projects. `.github/` and docs (Phase 4).

Source roadmap: `SeedBomb WPF to Avalonia migration plan.md` (Dec 29, 2026). All line numbers in task files are at commit `8873a5b`; those under `tools/WpfBaseline` are at `07df4cf`. Under `src/`, only `GeneratePage.xaml` has changed between that commit and `07df4cf`. Each Phase 1 task shifts lines in the files it edits or moves, so a later task locates text by content; `git show 8873a5b:<src/SeedBomb.Wpf path>` shows the original.

**Status (Dec 31, 2026):** P0-2 to P0-6 are committed (`2f9faf9`, `edc217e`, `53e0b65`, `28eaf99`, `07df4cf`). The Phase 0 exit awaits Ryan. Phase 1 has not started.

---

## Task loop

1. Lead plans: one task file. 2. `tests` writes the signal tests. 3. `csharp` ports (then `xaml`, from Phase 2). 4. Gate: clean build, green suites. 5. `screenshots` compares (from Phase 2). 6. `review` writes numbered findings to `migration/reviews/<task>.md`. 7. Lead marks each finding confirmed or rejected with evidence. 8. Any confirmed: back to the author, then the gate. 9. Lead commits. Ryan merges at each phase exit.

- One author at a time; agents share one working folder.
- Three failed rounds: lead splits or rewrites the task. Five: stop and ask Ryan.
- Ryan decides: P1-6 and P1-7 review, every phase exit, every merge, and any change to an answer under "Decisions".

## Commands (single owner; task files cite these names)

| Name | Command |
| --- | --- |
| BUILD | `dotnet build SeedBomb.slnx -c Release` |
| CORE | `dotnet run --project src/SeedBomb.Core.Tests/SeedBomb.Core.Tests.csproj -c Release` |
| BULK | `dotnet run --project src/SeedBomb.Bulk.Tests/SeedBomb.Bulk.Tests.csproj -c Release` |
| INTEG | `dotnet run --project tests/SeedBomb.Integration.Tests/SeedBomb.Integration.Tests.csproj -c Release` |
| WPF | `dotnet run --project src/SeedBomb.Wpf.Tests/SeedBomb.Wpf.Tests.csproj -c Release` |
| APP | `dotnet run --project src/SeedBomb.App.Tests/SeedBomb.App.Tests.csproj -c Release` (exists after P1-1) |
| One class | append `-- -class "<Namespace.ClassName>"` to a suite command |
| One method | append `-- -method "<Namespace.ClassName.Method>"` to a suite command |
| One namespace | append `-- -namespace "<Namespace>"` to a suite command |
| TOOL | `dotnet build tools/WpfBaseline/WpfBaseline.csproj -c Release` |

Every suite prints one summary line: `<Project>  Total: N, Errors: 0, Failed: 0, Skipped: 0, Not Run: 0`. `Total: 0` is a failure. `Skipped` is 0 unless a task file states a number (P1-7 adds tests that skip on Windows). Never use `dotnet test` as a gate.

## Baseline (measured Dec 29, 2026 at `2f9faf9`, Windows 11 build 26200, SDK 10.0.405 pinned by `global.json`, runtime 10.0.16)

| Suite | Total | Result |
| --- | --- | --- |
| BUILD | n/a | 0 warnings, 0 errors, `Validated 47 third-party components.` |
| CORE | 332 | pass |
| BULK | 163 | 3 of 3 runs passed here; **known flaky** (see below) |
| INTEG | 12 | pass |
| WPF | 521 | pass |

`dotnet test --solution SeedBomb.slnx -c Release --no-build` now runs: 1028 total, 0 failed. It stays informational.

- **Bulk flake:** `RuledGenerationTests.Random_lookup_changes_neither_choice_nor_candidates_with_batch_size` fails intermittently (`Expected: 8, Actual: 7`, `RuledGenerationTests.cs:864`). At `8873a5b` on SDK 11.0.101 it failed in 3 of 6 full runs; at `2f9faf9` on the pinned SDK it passed in 4 of 4 (three BULK runs and one `dotnet test` run), which is too few runs to call it fixed. Alone it passed 10 of 10. Likely an unlocked `List<Entity>` in the test helper (L38, L51-52), inferred not proven. The port does not touch Bulk, so BULK is not a gate for Phase 1 tasks; a BULK failure with exactly this one test is recorded, not blocking. Any other BULK failure blocks.
- **App + Wpf invariant:** after P1-1, `APP Total + WPF Total` must equal 521 plus every test added by the Phase 1 tasks done so far. Each task file states its expected totals, which assume the task order below.
- The roadmap's "502 Core, Bulk and Integration tests" is stale; the measured sum is 507.

## Standing rules for every task

- Port rules in `AGENTS.md` apply.
- **Existing assertions.** `AGENTS.md` forbids editing one. Phase 1 changes interfaces that existing assertions name (`ControlAppearance`, `typeof(Page)`, `ICollectionView`, WPF `Dispatcher`, `nint` handles). Where a task file lists a test line under "Mechanical test edits", the `tests` agent may change only the type or argument named there; the value asserted and the `Times` must not change. Anything else stops and goes to the lead. Ryan approved this exception (decision D-1).
- New public interfaces listed in a task's **Owns** line are approved by that task; any other public surface change stops and asks.
- Files move with `git mv`, keeping their path under the project (`src/SeedBomb.Wpf/Services/X.cs` to `src/SeedBomb.App/Services/X.cs`) and their namespace.
- `SeedBomb.App` builds with XML docs on and warnings as errors: every moved public member needs a doc comment, and a `<see cref>` to a type left in Wpf becomes `<c>TypeName</c>`.
- View models never use `ConfigureAwait(false)`.
- `tools/WpfBaseline` is not in `SeedBomb.slnx`, so BUILD does not compile it. A task that changes a signature the tool uses lists the tool file under **Files** and runs TOOL in its gate. The `tests` agent makes the tool edits; `csharp` cannot edit `tools/WpfBaseline`.

## Task order and dependencies

| Order | Task | Author | Depends on |
| --- | --- | --- | --- |
| 1 | P0-2 global.json | csharp | none |
| 2 | P0-3 baseline counts | lead | P0-2 |
| 3 | P0-4 WpfBaseline tool | tests | P0-3 |
| 4 | P0-5 screenshot agent check | screenshots | P0-4, D-2 |
| 4a | P0-6 active step numeral | csharp, lead | P0-4 |
| 5 | P1-1 create App, move 46 files | csharp, tests | Phase 0 exit |
| 6 | P1-2 dialogs and notifications | tests, csharp | P1-1 |
| 7 | P1-3 navigation and lifecycle | tests, csharp | P1-2 |
| 8 | P1-4 UI dispatcher | tests, csharp | P1-2 |
| 9 | P1-5 rule column grouping | tests, csharp | P1-1 |
| 10 | P1-6 interactive flag | tests, csharp, Ryan reviews | P1-1 |
| 11 | P1-7 secret store | tests, csharp, Ryan reviews | P1-6, D-3 |
| 12 | P1-8 move the rest | csharp, tests | P1-2 to P1-7 |

Single lane throughout: every Phase 1 task edits `RunViewModel.cs`, `App.xaml.cs` or the shared test files.

## Findings that changed the roadmap

1. Navigation already goes through the app's own `IAppNavigator.Navigate(Type)`. P1-3 is `Type` to `AppPage`, not a WPF-UI service replacement.
2. Dialogs need three operations: confirm, profile-name prompt, alert. The two file pickers behind `IFileDialogService` become async in P1-2, because Avalonia's storage pickers are async only. The About and lookup-picker dialogs stay in WPF behind `IAboutDialogService` and `ILookupRecordPicker`.
3. `RunViewModel.OutcomeGlyph` is a WPF-UI `SymbolRegular`. P1-2 replaces it with an app enum.
4. `SettingsViewModel` calls static `DesignThemeManager`, and `AppSettings` reads its `DefaultPaletteId`. P1-8 adds `IAppTheme` and moves the constant; the roadmap had no row for this.
5. The Linux token cache `ArgumentNullException` is already caught (`ProfileAuthService.cs:118-125`). The defect is silent: no persistence, no warning, on macOS too.
6. MSAL's extension package cannot tell a locked keyring from a missing keyring service through public API. P1-7 owns a classifier and a generic fallback.
7. The only Rules performance test measures preview generation (p95 under 50 ms), not the column list. Nothing guards grouping speed; P1-5 adds a guard.
8. `tools/Generate-ThirdPartyNotices.ps1:25` hardcodes the project list. P1-1 needs `SeedBomb.App` added there; `csharp` may edit that one file (decision D-4).
9. `*.md` is gitignored. `.gitignore` now has `!/migration/**/*.md`. `AGENTS.md` is ignored and stays uncommitted.
10. `tools/WpfBaseline` uses the dialog, navigation, timer and sign-in signatures that P1-2, P1-3, P1-4 and P1-6 change. Each of those tasks fixes the tool (see the standing rule).
11. Replacing the rule column `ICollectionView` with a rebuilt list clears the list selection on every rebuild, which would discard the unsaved rule draft. P1-5 keeps the selection in the view model and adds three tests for it.

## Decisions (Ryan, Dec 29, 2026)

| ID | Decision | Answer |
| --- | --- | --- |
| D-1 | "Mechanical test edits" exception above | **Allowed**, type-only, on the lines each task lists. |
| D-2 | Model for the `screenshots` agent | **`openai/gpt-6-luna`**, set in `opencode.jsonc`. P0-5 proves it can read images. |
| D-3 | Where macOS and Linux runs happen | **WSL for Linux.** macOS needs a `tests.yml` matrix on the port branch that Ryan adds (agents cannot push or edit `.github/`); until it exists, macOS steps are recorded as not run, never as passed. |
| D-4 | Who adds `'SeedBomb.App'` to `$OwnProjects` in the notices script | **`csharp`**, granted edit on `tools/Generate-ThirdPartyNotices.ps1` only. |
| D-5 | Without a keyring, share tokens in memory between Test connection and Connect for the session | **Yes**, in memory only. |
| D-6 | SDK pin in `global.json` | **Pin** to 10.0.x. |
| D-7 | Bulk test-helper race | **Carry** the flake; fix on `master` outside the port. |

## Open questions for Ryan (raised by the Dec 31, 2026 plan review; none is decided)

| ID | Question | Blocks |
| --- | --- | --- |
| Q-1 | D-1 says "type-only". The task files also list, under D-1, deleting a test constructor and `Dispose` (P1-4), changing `StaFact` to `Fact` and rewriting one assertion (P1-5), replacing a `ShowAsync` setup with `ConfirmAsync` (P1-2), removing unused `using` lines (P1-2, P1-3, P1-8) and changing a source path string (P1-8). Does D-1 cover the exact edit a task file spells out, with asserted values and `Times` unchanged? | P1-2 |
| Q-2 | Until the macOS matrix exists (D-3), does an unrun macOS keyring proof block P1-7 Step 3, or only the Phase 1 exit? | P1-7 |
| Q-3 | `tests.yml` runs Core, Bulk, Wpf and Integration; `seedbomb-publish.yml` runs Wpf only. After P1-1, the 106 tests moved to `SeedBomb.App.Tests` run in no workflow, and more move in P1-8. Agents cannot edit `.github/`. When does Ryan add APP to both workflows? | Phase 1 exit |
| Q-4 | Task gates use `git grep`, `git ls-files` and `dotnet list`, and P1-1 and P1-8 run a PowerShell move loop. `opencode.jsonc` allows none of these for `lead`, `csharp` or `tests`. Allow them, or does Ryan run those steps? | P1-1 |
| Q-5 | MSAL cannot detect a closed browser tab, so an abandoned interactive sign-in never returns and holds the session gate. This is true in the WPF app today. Add a timeout in Phase 1, or leave it for Phase 2 (P1-6 leaves it)? | none |
| Q-6 | P1-8 moves `AppPathsTests.cs` to `SeedBomb.App.Tests`. `Failed_legacy_move_keeps_using_the_legacy_folder_and_says_so` relies on an open file handle blocking a folder rename, which only Windows does, so it is expected to fail on Linux and macOS (not run there yet). Keep the file in Wpf.Tests, or skip that test off Windows? | Phase 1 exit |

## Phase exits

- **Phase 0:** BUILD clean; CORE, INTEG, WPF green at the baseline totals; baselines committed under `migration/visual/baseline/`; Ryan approves this task list.
- **Phase 1:** WPF app behaves as before (Ryan's manual pass: sign in, generate a small run, history, settings theme switch); `git grep -nE "System\.Windows|Wpf\.Ui" -- src/SeedBomb.App` prints nothing; APP green on Windows, macOS and Linux (D-3).
