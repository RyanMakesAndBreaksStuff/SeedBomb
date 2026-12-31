### Task P0-6: The active wizard step numeral is readable in every theme

**Author:** csharp (Step 3), lead (Steps 1, 2, 4, 5). Commands and rules: see `migration/MIGRATION.md`. Added Dec 31, 2026 at Ryan's request, after P0-4 recorded the defect (review finding 14) and Ryan's own screenshot showed it in Kiln dark as well as both Notes themes.

**Owns:** the numeral colour of the active step dot on the Generate page, and the regenerated baselines that show it.

**Cause:** `GeneratePage.xaml:87-92` sets the active dot to `DG.Accent` but leaves the numeral at `DG.Text3` (`:64`). `DG.OnAccent` is the palette's text-on-accent colour (`DesignThemeManager.cs:129`, `Shared.xaml:50`) and is what primary buttons use.

**Files:**

- Modify: `src/SeedBomb.Wpf/Views/Pages/GeneratePage.xaml:61-65, 87-92` — name the numeral, set its colour in the active trigger
- Regenerate: `migration/visual/baseline/**/*.png` — only captures that show the Generate page's step strip
- Signal: `dotnet run --project tools/WpfBaseline/WpfBaseline.csproj -c Release -- "$env:TEMP\opencode\p06" --compare migration/visual/baseline` — which captures differ

Not in scope: primary buttons taking the Windows accent colour; the done-step tick colour; any other file.

- [x] **Step 1: Establish the observable pre-change signal**

```powershell
git grep -n "DG.OnAccent" -- src/SeedBomb.Wpf/Views/Pages/GeneratePage.xaml
dotnet run --project tools/WpfBaseline/WpfBaseline.csproj -c Release -- "$env:TEMP\opencode\p06-before" --compare migration/visual/baseline
```

- [x] **Step 2: Capture the current signal**

Run: the commands in Step 1.

Expected: the grep prints nothing; the tool prints `Wrote 144 of 144 captures.` and `Differences: 0`.

- [x] **Step 3: Implement the minimum fix**

In `src/SeedBomb.Wpf/Views/Pages/GeneratePage.xaml`, add `x:Name="Numeral"` to the `TextBlock` at `:61` (the one bound to `Glyph` inside `Dot`), and add one setter as the last line inside the `IsActive` `DataTrigger` (`:87-92`):

```xml
                            <Setter TargetName="Numeral" Property="Foreground" Value="{DynamicResource DG.OnAccent}" />
```

Nothing else changes: no new resource, no literal colour, no change to the `IsDone` trigger.

- [x] **Step 4: Confirm the signal changed, and nothing else did**

Run: BUILD, then WPF.

Expected: `0 Warning(s)`, `0 Error(s)`; `Total: 521, ... Failed: 0`.

Run: `dotnet run --project tools/WpfBaseline/WpfBaseline.csproj -c Release -- "$env:TEMP\opencode\p06-after" --compare migration/visual/baseline`

Expected: exit code 4, `Wrote 144 of 144 captures.`, and every `Differs:` line names one of these captures: `generate-step0` to `generate-step3`, `first-run`, `sign-in`, `sign-in-error`, `run-sheet-running`, `run-sheet-linking`, `run-sheet-failed`, `dialog-confirm`, `dialog-profile-name`, `dialog-lookup-picker`. Any other name is a regression: stop. (Observed: 64 files across 12 of those names; `dialog-lookup-picker` and the 960x560 run-sheet and confirm captures cover the strip and did not change.)

Run: the tool into `migration/visual/baseline`, then again with `--compare migration/visual/baseline` into a temp directory.

Expected: exit 0 and `Differences: 0`. The lead opens `generate-step0.png` in all four themes and confirms the numeral is readable.

Run: `git status --short`

Expected: `GeneratePage.xaml` modified; modified PNGs only with the capture names above.

- [x] **Step 5: Commit the coherent change**

```bash
git add src/SeedBomb.Wpf/Views/Pages/GeneratePage.xaml migration/visual/baseline migration/tasks/P0-6-active-step-numeral.md
git commit -m "Make the active wizard step numeral readable in every theme"
```
