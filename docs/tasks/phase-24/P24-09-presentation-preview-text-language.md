# P24-09 - Presentation: which preview text is shown highlighted, and the wrap switch

Status: done
Depends on: none (independent of P24-01 ... P24-08; can run in any order relative to them)

## Goal
First card of the "JSON text with LoomEditor" feature (phase 24, owner request of 2026-12-15): the `Text` view of the cell preview pane shows a JSON value in a LoomEditor control with JSON colouring instead of the plain text box. This card puts the whole decision in `CellPreviewViewModel` so both heads only follow two properties: **which language** the text is in, and **whether the highlighted editor is used** at all. It also adds a `Wrap` switch shared by both views of the text and lifts the "start of the value" cap for JSON that the editor can show whole. No head code.

Exists today (checked in the code at `7917d55`):
- `src/Squill.Presentation/Results/CellPreviewViewModel.cs`: `IsJson` (set only by `Show`, true when `TryPretty` parsed the value), `Text` (pretty-printed for JSON), `IsTruncated` / `FullValue` / `Notice` (the head of a value over `MaxShownLines` = 2,000 lines or `MaxShownChars` = 10,000 chars, computed by `Head`; those caps were measured on the **native text box**), `ViewMode` (`Tree` / `Text`), `IsTreeShown`, `IsBinary`, `CanEdit`, `ViewChanged` (raised on every property change; the heads re-`Sync` on it). `Refresh` has two paths: a long JSON value (`LongPaste.IsLong`) is pretty-printed and checked in the background, a short one inline; both call `Head(...)` and then `Show(...)`. `ShowAll` (the `Show all` button) replaces the head by the whole value.
- Tests: `tests/Squill.Presentation.Tests/Query/CellPreviewTests.cs` (view-model built on a fake result, see its helpers) and `tests/Squill.Presentation.Tests/Results/CellPreviewTextTests.cs` (static helpers `Head`, `TryPretty`, `NormalizeLineBreaks`).
- UI texts: `src/Squill.Presentation/Localization/UiTextCatalogEn.cs` / `UiTextCatalogFr.cs` (`preview.*` keys near line 376 and 442).

## Design decisions (final)
- New public enum in `Results/CellPreviewViewModel.cs` (next to `JsonViewMode`): `PreviewTextLanguage { PlainText, Json }`. Only JSON this phase; XML and SQL are optional later cards (phase section). The heads map `Json` to LoomEditor's built-in language id `"json"`.
- New observable properties, **set only in `Show(...)`** (so the editor is never swapped while the user types, even when the text stops being valid JSON):
  - `TextLanguage` (`PreviewTextLanguage`, private set): `Json` when `isJson`, else `PlainText`.
  - `UseHighlightedText` (`bool`, private set): `isJson && full is null && value.Length <= MaxHighlightedChars`. Binary cells go through `Show(false, "", null)` and get `false`. A JSON value that does not parse (an invalid value in a JSON column) stays on the plain text box, as today.
- New constant `public const int MaxHighlightedChars = 1_000_000;` (XML doc: the longest pretty-printed JSON text the pane gives to the highlighted editor; LoomEditor draws only the visible lines, so the native-box caps do not apply to it; above it the pane keeps the cheap plain path). P24-10 measures it on the WinUI exe and may lower it (one constant, Done notes).
- **Cap for JSON**: in both paths of `Refresh` and in `ShowAll`, the head is not taken when the pretty text parsed and is at most `MaxHighlightedChars` long: `var head = ok && pretty.Length <= MaxHighlightedChars ? null : Head(pretty);` (inline path: same rule with `isJson` / `value`). So a 50 KB JSON value is shown whole, highlighted and editable; a 5 MB one keeps today's head, notice, read-only box and `Show all` (which, past the cap, fills the plain box exactly as today). Plain text keeps `MaxShownLines` / `MaxShownChars` unchanged.
- Text stays **pretty-printed** (today's behaviour; LoomEditor 0.7.0 folds by indentation only, `IndentRangeProvider`, so a one-line stored form could not fold). `Apply` is unchanged: it writes the edited text, as today.
- New observable `WrapLines` (`bool`, public get/set, default `false`, kept per result for the session, not saved in settings) and `WrapLabel => UiText.Get("preview.wrap")`. Heads apply it to the editor (`WordWrap`) and to the plain box (`TextWrapping`). `ShowWrap => !IsBinary` (the heads also hide it with the tree and the map, like `Format`).
- UI text (both catalogs): `preview.wrap` = `Wrap lines` / `Retour à la ligne`.
- No interface for a "highlighted text editor" in Presentation or Platform: the view-model never touches a control; each head hosts the LoomEditor control directly in its pane (P24-10, P24-11), as it hosts the text box today. `ISqlEditor` is for query tabs and is not reused.

## Out of scope
- Head code (P24-10, P24-11). XML / SQL detection and highlighting, a plain-text LoomEditor for long non-JSON text, a "pretty / as stored" switch (phase section, optional later cards). Raising the plain-text caps.

## Tasks
- [x] Tests first in `tests/Squill.Presentation.Tests/Query/CellPreviewTests.cs` (reuse its fake result helpers), names `Method_Scenario_Expected`; see them fail:
  - JSON object cell (text column, value `{"a":[1,2],"b":"x"}`): `TextLanguage == Json`, `UseHighlightedText`, `Text` is the pretty form.
  - JSON array in a JSON-typed column: same.
  - Plain long text (100 chars, no braces): `PlainText`, not highlighted.
  - Invalid JSON in a JSON-typed column (`{"a":`): `PlainText`, not highlighted, `IsJson` false.
  - JSON of about 50,000 pretty chars (over `MaxShownChars`, under `MaxHighlightedChars`; use the long, background path and await `Pending`): not truncated, `Notice` null, highlighted, `CanEdit` follows the cell.
  - JSON over `MaxHighlightedChars` (build it with a `StringBuilder`, e.g. an array of 120,000 short objects): truncated, `Notice` set, not highlighted; after `FormatCommand` (`Show all`, await `Pending`): not truncated, still not highlighted.
  - Binary cell: not highlighted.
  - Editing: on a highlighted, editable cell set `Text` to an invalid JSON: `UseHighlightedText` and `TextLanguage` unchanged, `Error` set, `IsDirty`.
  - `WrapLines` defaults to false; setting it raises `ViewChanged`; selecting another cell keeps it.
- [x] If an existing test asserts the head (`IsTruncated`, `Notice`) of a **JSON** value now under the cap, keep its intent by switching it to a non-JSON text or to a JSON value over `MaxHighlightedChars`, and list each changed test in the Done notes (never delete or loosen one).
- [x] Implement the enum, the constant, the properties and the cap rule; add `preview.wrap` to both catalogs (parity and used-keys tests green).
- [x] XML doc on every new public member (`<summary>`, no restating the name); grep check.

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` 0 warnings; `rtk bypass dotnet test --solution Squill.slnx -c Release` green (catalog parity, string scanner, the new facts).
- No head file changed; no new package.

## Risks
- Both heads `Sync` from `Text` on every change: with the cap lifted, a 1 MB JSON now reaches the head as a string. The heads must route it to the editor only (P24-10 / P24-11 never fill the native box with it).

## Suggested commit message
Decide in the preview view-model when a JSON value is shown highlighted, and add a wrap switch

## Done notes
- Implemented as specified. `WrapLabel` is `static` (CA1822 is an error, it reads no instance data); heads bind it as `CellPreviewViewModel.WrapLabel`.
- Existing tests adapted (intent kept, none loosened): the big-JSON fixture for the head cases is now a new row 8 (`huge`, 120,000 objects, over `MaxHighlightedChars`): `Refresh_HugePrettyJson_ShowsHeadReadOnly`, `Text_TruncatedHeadRoundTrip_IsNeverDirty`, `Format_Truncated_ShowsWholeTextAndClearsNotice`, `Apply_AfterShowAll_StoresShownTextWithLf` (cell (7, 2) instead of (5, 2)); `Refresh_ShortMinifiedJsonWithManyLines_ShowsHead` became `Refresh_PlainTextWithManyLines_ShowsHead` (plain multi-line text, JSON under the cap is no longer cut). The old 3,000-object row (5) now serves the "50 KB JSON is whole and highlighted" test.
- Hand-over for P24-10 / P24-11: route `UseHighlightedText` to the editor only; a pretty text up to 1,000,000 chars reaches `Text`; `TextLanguage.Json` maps to LoomEditor id `"json"`.
