### Task P0-5: The `screenshots` agent can open and describe two baseline PNGs

**Author:** screenshots, on `openai/gpt-6-luna` (decision D-2 in `migration/MIGRATION.md`).

**Owns:** proof that the comparison step of the task loop works in this OpenCode install, and the report format for `migration/visual/`.

**Files:**

- Create: `migration/visual/P0-5-agent-check.md` — the agent's description of two baselines
- Signal: the content of that file checked against the fake data in `tools/WpfBaseline/FakeData.cs`

- [x] **Step 1: Establish the observable pre-change signal**

```powershell
opencode debug agents | ConvertFrom-Json | Where-Object id -eq screenshots | ForEach-Object { $_.model | ConvertTo-Json -Compress }
Test-Path migration/visual/P0-5-agent-check.md
```

- [x] **Step 2: Capture the current signal**

Run: the commands in Step 1.

Expected: a model line naming `openai` and `gpt-6-luna` (decision D-2), and `False`.

- [x] **Step 3: Implement the minimum fix**

The lead launches the `screenshots` subagent with exactly this prompt:

```text
Open these two images and describe each one. Do not guess: if you cannot open an image, say so.
1. migration/visual/baseline/kiln-light/1100x800/history.png
2. migration/visual/baseline/kiln-dark/1100x800/connections-editing.png
For each image write: (a) the window title bar text, (b) every navigation item label in order,
(c) which navigation item is selected, (d) the page heading, (e) the number of data rows visible
and the text of the first row, (f) the background colour as light or dark.
Then list every visual difference between the two images' navigation panes.
Write the result to migration/visual/P0-5-agent-check.md under the headings
"Image 1", "Image 2" and "Differences". Edit no other file.
```

- [x] **Step 4: Confirm the signal changed, and nothing else did**

Run: `Get-Content migration/visual/P0-5-agent-check.md`

Expected, checked by the lead against the PNGs and `FakeData.cs`:

- Image 1: navigation items `Generate, Profiles, History` then `Connections, Settings, About`; `History` selected; six rows; light.
- Image 2: `Connections` selected; the profile named `Contoso Test` in the editor; dark.
- No statement that an image could not be opened.

Any wrong answer on (b), (c), (e) or (f) fails the task: the model cannot do the comparison job. Report to Ryan with the file; do not retry with a looser prompt.

Run: `git status --short`

Expected: only `migration/visual/P0-5-agent-check.md` is new.

- [x] **Step 5: Commit the coherent change**

```bash
git add migration/visual/P0-5-agent-check.md
git commit -m "Confirm the screenshots agent can read baseline images"
```

Result (Dec 31, 2026, `openai/gpt-6-luna`): passed. (b), (c), (e) and (f) are right for both images. The prompt did not ask about the editor, so the report does not name `Contoso Test`. One weakness to plan around in Phase 2: under Differences it says the navigation labels and icons "appear the same", although their colours invert between the light and dark themes. Comparison prompts must ask for colour differences explicitly.
