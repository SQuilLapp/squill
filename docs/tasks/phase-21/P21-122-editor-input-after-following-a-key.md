# P21-122 - Query tab editor stops accepting typed text after following a foreign key and coming back

Status: todo
Depends on: P21-119, P21-121

## Goal
Investigation card for a bug seen **once** during the P21-119 drive on the published WinUI exe (PostgreSQL, before P21-121): after following a foreign key from the grid (a new query tab opened and ran the follow query, which failed with `42883`) and going back to the original query tab, that tab's editor no longer accepted typed text; a new query tab worked. It was not reproduced since and nobody knows the cause. Reproduce it on WinUI and Avalonia first, find the cause, fix it in SQuilL, and leave a regression test where a head can test it (Avalonia headless) or a documented manual drive where it cannot (WinUI). If it cannot be reproduced, the card ends with the documented attempts and no code change (see "Stop rules").

Exists today (checked in the code, starting points, not conclusions):
- **One query view per head, the editor control is re-parented on every tab switch.** WinUI `src/Squill.App.WinUI/Views/QueryTabView.cs` `Show(QueryTabViewModel?)`: `_editorHost.Child = null`, then `_editorHost.Child = (tab.Editor as IEditorControl)?.Control`; it also re-attaches `_parameters` / `_conflict`, rebinds commands and results. Avalonia `src/Squill.App.Avalonia/Views/QueryTabView.axaml.cs` does the same with `EditorHost.Child` (around lines 186 ... 199). The editor controls are the owner's `LoomEditor.WinUI` / `LoomEditor.Avalonia` NuGet packages (0.7.0) behind `LoomSqlEditor` / `AvaloniaSqlEditor`.
- **Key routing around the editor**: WinUI `_editorHost.PreviewKeyDown += OnEditorPreviewKeyDown` (run, rename, bookmarks... through `KeymapInput.Matches(..., KeymapScope.Editor)`); Avalonia `EditorHost.AddHandler(KeyDownEvent, OnEditorPreviewKeyDown, RoutingStrategies.Tunnel)`.
- **Nothing sets a query tab's editor read-only**: `IsReadOnly` of `LoomSqlEditor` / `AvaloniaSqlEditor` is set only by the data compare views (`DataCompareView`). Rule it out first with a breakpoint or a log, do not assume it.
- **The grid around a follow** (WinUI `src/Squill.App.WinUI/Controls/DataGridCanvas.cs`): a click on the follow button raises `FollowCellRequested` and returns at once (no capture); `Ctrl+B` raises `ForeignKeyRequested` and returns; the choice menu is a `MenuFlyout` shown on the canvas (`FollowMenuCell` cleared on `Closed`); the follow tooltip is a cached `ToolTip` opened explicitly (`_followTip.IsOpen = true`, P21-119 Outcome); `OnCharacterReceived` starts a cell edit (`edit.Begin(character)`) when the grid surface has focus, so typed characters go to the grid, not the editor, if focus stayed there; `OnResultsReplaced` calls `FocusSurface()` when the grid had focus.
- **The follow itself** is Presentation (`WorkspaceViewModel.FollowOnAsync`: `AddTab`, `PresetValues`, `RunCommand`), shared by both heads; the new tab becomes the active tab while the source tab's grid event handler is still on the stack.

## Design decisions (final)
- **Reproduce before changing anything.** Drive the published exe of each head (recipe 3, `tools/visual/Drive-Window.ps1`: `Click`, `Key`, `Type`, `Dump`), on the PostgreSQL scenario of P21-121 "Drive" (trust-auth workaround, `ventes.commandes`, `ventes.avoirs`). Matrix, each variant at least 3 times, recorded in the Done notes as a table (variant, head, tries, reproduced yes / no):
  1. Follow that **succeeds** (after P21-121) from the cell button, from `Ctrl+B`, from the context menu, and through the two-item choice menu of `avoirs.commande_id`.
  2. Follow whose run **fails** (the condition of the original sighting): rename the referenced table from `psql` in the container (`alter table ventes.clients rename to clients_x`) **without** refreshing the explorer, so the stale snapshot generates a query that fails with `42P01`; follow `commandes.client_id`. Rename it back afterwards.
  3. Way back to the source tab: click its tab header; `Ctrl+Tab` / the keymap's next-tab action if one exists; close the opened tab (the workspace selects a neighbour).
  4. Then: click into the source editor and `Type` text; also `Type` without clicking first (focus left where the switch put it). Check that the text arrives (`Dump` the editor value or capture).
- **Find the cause by observation, not by guess.** Candidates to check, in this order, each confirmed or ruled out in the Done notes: (a) focus left on the grid surface or on an open flyout / tooltip after the switch (WinUI `FocusManager.GetFocusedElement(XamlRoot)`, Avalonia `TopLevel.FocusManager.GetFocusedElement()`, logged to the debug log temporarily); (b) the editor's text input not re-armed after being detached and re-attached while it had focus (compare a plain tab switch with focus in the editor against the follow path); (c) a key handler on the view's path marking text keys handled (`OnEditorPreviewKeyDown`, window accelerators, the keymap); (d) a pointer capture or the follow tooltip / menu still open over the editor; (e) `IsReadOnly` (expected ruled out, see above).
- **The fix lives in SQuilL**, at the smallest place that removes the cause (for example: clear the grid's transient follow UI and move focus to the editor of the tab being shown in `Show`, or close the tooltip / flyout before raising the follow event). Never edit `D:\LoomEditor` or the package: if the cause is inside LoomEditor, write a minimal repro (steps, package version, what the control does) in the Done notes for the owner, and add the SQuilL-side workaround only if it is small and certain; otherwise stop (see "Stop rules").
- **Regression check**: Avalonia, a headless UI test in `tests/Squill.App.Avalonia.Tests` (precedents `ExplorerAndTabsTests.cs`, `GridEditingUiTests.cs`, `Headless.cs`): open a query tab with a SQLite result that has a foreign key, follow it (`OpenReferencedRowCommand`), switch back to the source tab, send text input to the editor through the headless keyboard, assert the editor text changed. It must fail before the fix when the cause is head-side and reproducible headless; if the cause cannot be reached headless, say so and keep the test as a guard. WinUI (no UI test host): the reproduction steps above are written in the Done notes as the manual drive, and a text-check test in `tests/Squill.App.WinUI.Tests` pins the fix line if the fix is in `QueryTabView.cs` / `DataGridCanvas.cs` (precedent `ForeignKeyMenuTests.cs`).

## Out of scope
- The follow SQL or values (P21-121), the Avalonia follow button (P21-120), any redesign of the single shared query view or of focus handling beyond the cause found.
- Fixing LoomEditor itself.

## Tasks
- [ ] Build and publish both heads (`eng/check-aot-warnings.ps1 -Head WinUI`, `-Head Avalonia`), start the PostgreSQL scenario (P21-121 "Drive", steps 1 and 2).
- [ ] Run the reproduction matrix on WinUI, then Avalonia; record the table.
- [ ] If reproduced: find the cause (candidates above, temporary logging removed before the commit), write the failing regression test (Avalonia headless) or the text-check test (WinUI), fix, re-run the matrix variant that failed on both heads.
- [ ] If the cause is the same on both heads, fix both in this card; if only one head is affected, say why the other is not.
- [ ] Recipe 2 and 3 acceptance (WinUI with `Squill.Windows.slnx`), `ThemeLookupScanTests` and existing UI tests green.
- [ ] Close everything: both published exes, `rtk pwsh tools/visual/New-PostgresScenario.ps1 -Action Stop` (check `podman ps -a`), `rtk dotnet build-server shutdown`.

## Stop rules
- **Not reproduced** after the whole matrix on both heads: no code change, no speculative fix. Status `done` with Done notes "not reproduced", the full table, and the candidates that were checked anyway (for example focus after the switch logged as the editor). The index row says "not reproduced".
- **Cause inside LoomEditor** and no small, certain workaround in SQuilL: stop with the repro for the owner and a proposed card (for example a LoomEditor version bump once fixed upstream).

## Acceptance criteria
- Recipe 2 and 3 acceptance ([recipe.md](recipe.md)), both heads.
- Either the bug is reproduced, its cause named with evidence, fixed, and guarded by a test (Avalonia headless, WinUI text check plus the documented drive), and the failing variant re-driven without the bug on both heads; or the card closes under "Stop rules" with the full table.

## Risks
- **Intermittent**: one sighting in many drives. Timing (the follow runs while the source grid's pointer or key handler is still on the stack) may matter: try both a fast `Type` right after the switch and a slow one after a `Wait`.
- **Drive tools and focus**: `Drive-Window.ps1` brings the window to the foreground and may itself move focus; note in each row how focus was set before typing. A `Type` that lands in another window must never happen (foreground check of P20-01).
- **Avalonia popups** are invisible to the capture tools (P20-19): check flyout and tooltip state through the view or a temporary log instead.

## Suggested commit message
Keep the query editor typable after following a foreign key and coming back
