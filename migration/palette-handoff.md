# SeedBomb color handoff

Jan 1, 2027 · @Big Dog

## Token roles

All three palettes use the same 19 token names, each with a light and a dark value. Write them as CSS variables (`--bg`, `--surface`) so a theme swap changes values only.

| Token | Use |
| --- | --- |
| `bg` | Window background, under the glows |
| `bg2` | Alternate background |
| `surface` | Cards, panels, dialogs |
| `surface2` | Header, footer, hover fills |
| `surface3` | Tracks, pressed fills |
| `border` | Card edges and dividers |
| `border-strong` | Emphasized edges |
| `interactive-stroke` | Outlines of inputs, checkboxes and other controls |
| `text`, `text2`, `text3` | Primary, secondary, muted text |
| `accent` | Primary button fill, selection |
| `accent-strong` | Primary button hover and pressed |
| `accent-ink` | Text and icons on an accent fill |
| `accent-2` | Second accent |
| `danger`, `warn`, `good`, `info` | Status |

## Paper and Signal

Ink on paper in light, warm graphite with a paper-colored primary in dark, and red as the signal color. Source: “Paper and Signal glass” in the glass swatch sheet.

| Token | Light | Dark |
| --- | --- | --- |
| `bg` | `#e8e8e4` | `#14110f` |
| `bg2` | `#f7f7f5` | `#0f0d0b` |
| `surface` | `#ffffff` | `#211c19` |
| `surface2` | `#f2f2ef` | `#2c2622` |
| `surface3` | `#e6e6e0` | `#3a322c` |
| `border` | `#dcdcd6` | `#4a413a` |
| `border-strong` | `#b9b9b0` | `#6b6058` |
| `interactive-stroke` | `#8a8a82` | `#9a8f86` |
| `text` | `#111111` | `#f6f2ee` |
| `text2` | `#33332f` | `#e0d9d2` |
| `text3` | `#5f5f59` | `#b3a99f` |
| `accent` | `#111111` | `#f2ede8` |
| `accent-strong` | `#000000` | `#ffffff` |
| `accent-ink` | `#ffffff` | `#14110f` |
| `accent-2` | `#c0261d` | `#ff6b5e` |
| `danger` | `#c0261d` | `#ff8f86` |
| `warn` | `#b0231b` | `#f0c460` |
| `good` | `#4d6a1f` | `#9bcf7a` |
| `info` | `#4d6a1f` | `#92b2ff` |

In the mocks, `accent-2` marks the selected navigation item and the current step.

⚠️ Light mode cannot separate statuses by color: `danger` equals `accent-2`, `warn` is a near-identical red, and `info` equals `good`. Give every status an icon or a word.

## Mulberry

Violet primary with teal as the second accent, on lilac-tinted neutrals. Source: `workbenchTokens.ts` in the Mulberry zip.

| Token | Light | Dark |
| --- | --- | --- |
| `bg` | `#f8f4fb` | `#000000` |
| `bg2` | `#fcfaff` | `#08060b` |
| `surface` | `#ffffff` | `#100c15` |
| `surface2` | `#f1eaf7` | `#1a1421` |
| `surface3` | `#e4d8ee` | `#271e30` |
| `border` | `#d3c3e2` | `#3b2f47` |
| `border-strong` | `#a58bbd` | `#5a4a69` |
| `interactive-stroke` | `#6e5688` | `#a898b8` |
| `text` | `#170c20` | `#f7f2fb` |
| `text2` | `#3f2c52` | `#dccfe6` |
| `text3` | `#5e4876` | `#ab9cbb` |
| `accent` | `#6b1fa8` | `#d7a6f5` |
| `accent-strong` | `#531587` | `#c88af0` |
| `accent-ink` | `#ffffff` | `#1c0a2a` |
| `accent-2` | `#085768` | `#7fd8e6` |
| `danger` | `#9a2020` | `#ff9a90` |
| `warn` | `#7a4d00` | `#f2c466` |
| `good` | `#135c37` | `#62d69b` |
| `info` | `#3a4db5` | `#98b0ff` |

Mulberry also has a code well that stays dark in both modes. A filled button inside it uses `code-accent` as the fill and `code` as the text.

| Token | Light | Dark |
| --- | --- | --- |
| `code` | `#100c15` | `#000000` |
| `code-text` | `#f7f2fb` | `#f7f2fb` |
| `code-text2` | `#dccfe6` | `#dccfe6` |
| `code-text3` | `#ab9cbb` | `#ab9cbb` |
| `code-accent` | `#d7a6f5` | `#d7a6f5` |
| `code-good` | `#62d69b` | `#62d69b` |
| `code-warn` | `#f2c466` | `#f2c466` |
| `code-danger` | `#ff9a90` | `#ff9a90` |

## Graphite

Monochrome: pure-black dark and near-white light, with color only from `accent-2` blue and the status tones. Source: `workbenchTokens.ts` in the Graphite zip.

| Token | Light | Dark |
| --- | --- | --- |
| `bg` | `#f6f6f6` | `#000000` |
| `bg2` | `#fbfbfb` | `#060606` |
| `surface` | `#ffffff` | `#0f0f0f` |
| `surface2` | `#eeeeee` | `#191919` |
| `surface3` | `#e0e0e0` | `#262626` |
| `border` | `#cfcfcf` | `#3a3a3a` |
| `border-strong` | `#9c9c9c` | `#595959` |
| `interactive-stroke` | `#666666` | `#a0a0a0` |
| `text` | `#0a0a0a` | `#fafafa` |
| `text2` | `#333333` | `#d4d4d4` |
| `text3` | `#555555` | `#a5a5a5` |
| `accent` | `#111111` | `#f2f2f2` |
| `accent-strong` | `#000000` | `#ffffff` |
| `accent-ink` | `#ffffff` | `#0a0a0a` |
| `accent-2` | `#0a5aa8` | `#8ec5ff` |
| `danger` | `#a8281f` | `#ff8f86` |
| `warn` | `#7a4d00` | `#f0c460` |
| `good` | `#17663f` | `#62d69b` |
| `info` | `#2a4bb0` | `#92b2ff` |

Graphite also defines a code well that stays dark in both modes. A filled button inside it uses `code-accent` as the fill and `code` as the text, because light-mode `accent` disappears there.

| Token | Light | Dark |
| --- | --- | --- |
| `code` | `#0f0f0f` | `#000000` |
| `code-text` | `#fafafa` | `#fafafa` |
| `code-text2` | `#d4d4d4` | `#d4d4d4` |
| `code-text3` | `#a5a5a5` | `#a5a5a5` |
| `code-accent` | `#f2f2f2` | `#f2f2f2` |
| `code-good` | `#62d69b` | `#62d69b` |
| `code-warn` | `#f0c460` | `#f0c460` |
| `code-danger` | `#ff8f86` | `#ff8f86` |

## Glass, glows and tints

Glows and soft tints are alpha versions of the tokens above, so they need no new colors.

| Layer | Light | Dark |
| --- | --- | --- |
| Soft tint (selected row, status banner) | color at 12% | color at 16% |
| Glass card fill | `surface` | `surface` plus a 7% white layer |
| Glass card border | `border` | white at 18% |
| Backdrop blur | 14px | 14px |

For Paper and Signal, the swatch sheet builds the window background like this, ending on `bg`:

| Glow (size, position) | Light | Dark |
| --- | --- | --- |
| 45% × 40% at 8% 5% | `accent` 12% | `accent` 45% |
| 40% × 45% at 95% 95% | `accent-2` 12% | `accent-2` 38% |
| 40% × 40% at 70% 10% | none | `accent` 25% |

Each glow fades to transparent at 70%.

Mulberry and Graphite use the quieter values from their token files: `accent` 14% and `accent-2` 12% in light, 20% and 16% in dark. Their header is `surface2` at 92% and their glass panel is `surface` at 85%. Mulberry also raises light-mode soft tints to 20%.

The sheet uses a 10px corner radius. The mocks round their large panels to 20px.

## Contrast

Text and button labels pass 4.5:1 on solid surfaces with one near miss, and control outlines pass 3:1 with one exception. Each figure is the lowest ratio across `bg`, `bg2` and the three surfaces.

| Pair | P&S light | P&S dark | Mulberry light | Mulberry dark | Graphite light | Graphite dark |
| --- | --- | --- | --- | --- | --- | --- |
| `text` | 15.1 | 11.3 | 13.8 | 14.5 | 15.0 | 14.5 |
| `text2` | 10.1 | 9.0 | 9.1 | 10.7 | 9.6 | 10.2 |
| `text3` | 5.1 | 5.4 | 5.8 | 6.2 | 5.7 | 6.1 |
| `accent` as text | 15.1 | 10.8 | 6.4 | 8.1 | 14.3 | 13.5 |
| `accent-2` as text | 4.7 | **4.49** | 6.0 | 9.8 | 5.2 | 8.4 |
| Weakest status color | 4.7 | 5.7 | 5.3 | 7.6 | 5.3 | 6.9 |
| `accent-ink` on `accent` | 18.9 | 16.2 | 8.8 | 9.5 | 18.9 | 17.7 |
| `interactive-stroke` | **2.8** | 4.0 | 4.6 | 6.0 | 4.4 | 5.8 |

- **Paper and Signal light outlines:** `interactive-stroke` is under 3:1 on `bg` and `surface3`. Use it on white cards only, or use `text3` for outlines elsewhere.
- **Paper and Signal dark red:** `accent-2` text is just short on `surface3`. Use it for markers there, not small text.
- **Glows are not in these figures.** At the center of the 45% dark glow, Paper and Signal primary text drops to about 4.2:1, so keep text on cards.
