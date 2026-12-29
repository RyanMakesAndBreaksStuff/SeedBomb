### Task P0-3: Passing counts for all four suites are recorded on Windows

**Author:** lead. Commands: see `migration/MIGRATION.md`.

**Owns:** the "Baseline" table in `migration/MIGRATION.md`. Every later task compares against it.

**Files:**

- Modify: `migration/MIGRATION.md` ("Baseline" section) — measured totals after P0-2
- Signal: BUILD, CORE, BULK, INTEG, WPF — summary lines

- [ ] **Step 1: Establish the observable pre-change signal**

```powershell
git log --oneline -1 -- global.json
```

- [ ] **Step 2: Capture the current signal**

Run: the command in Step 1.

Expected: one line, `Restore global.json with the MTP test runner`. The baseline table in `MIGRATION.md` was measured before that commit, at `8873a5b` with SDK 11.0.101, so it is not yet valid for the pinned SDK.

- [ ] **Step 3: Implement the minimum fix**

Run each command once, in this order, never in parallel: BUILD, CORE, INTEG, WPF. Then run BULK three times.

In `migration/MIGRATION.md`, update the "Baseline" heading's commit, date and SDK, and each row's Total and Result from the summary lines. For BULK record the three results, for example `163, 2 of 3 passed`, and the name of any failing test.

- [ ] **Step 4: Confirm the signal changed, and nothing else did**

Run: `git diff --stat`

Expected: only `migration/MIGRATION.md` changed.

Expected totals: CORE 332, INTEG 12, WPF 521, BULK 163, every `Failed: 0` except the known Bulk flake named in `MIGRATION.md`. A different total, any CORE, INTEG or WPF failure, or a BULK failure in any other test, stops Phase 0: report it to Ryan.

- [ ] **Step 5: Commit the coherent change**

```bash
git add migration/MIGRATION.md
git commit -m "Record the Phase 0 test baseline"
```
