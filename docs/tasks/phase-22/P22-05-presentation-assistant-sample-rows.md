# P22-05 - AI assistant: the per-request sample rows choice (Presentation)

Status: done
Depends on: P21-94

## Goal
The `Allow sample rows` setting (`AssistantSettings.SendSampleRows`) does nothing today: P21-93 decided that rows are sent only when the setting is on **and** the user ticks it for the request, but the query tab never offers that tick (ADR 0019: "the heads do not offer that choice yet"). Add the choice to `AssistantViewModel` and feed the current result to the context builder.

Exists today (checked in the code at `14f14d9`):
- `src/Squill.Platform/Assistant/AssistantContextBuilder.cs`: `AssistantContextInput(..., IReadOnlyList<string>? SampleColumns = null, IReadOnlyList<IReadOnlyList<string?>>? SampleRows = null)`; `Build` adds a `Sample rows (...)` section only when `settings.SendSampleRows` and `SampleColumns` is non-empty, with at most `MaxSampleRows = 5` rows and values capped at `MaxValueChars = 100`. Tested in `tests/Squill.Platform.Tests/Assistant/AssistantContextBuilderTests.cs`.
- `src/Squill.Presentation/Assistant/AssistantViewModel.cs`: `PrepareAsync` builds `new AssistantContextInput(instruction, dialect.ToString(), "", sql, ReferencedTables(sql, dialect), _schema(), _profile.Environment, Redact())`, never with sample data.
- `src/Squill.Presentation/AppComposition.cs` line ~125: `workspace.AssistantFactory = tab => new AssistantViewModel(tab.Editor, tab.Session.Profile, () => tab.Session.Schema, settings, secretStore, assistantProviders, () => tab.LastFailure, copyToClipboard)`.
- The tab's current result: `QueryTabViewModel.SelectedResult` (`ResultViewModel?`), whose `DisplayGrid` is an `IGridDataSource` (`Columns`, `RowCount`, `GetCell(row, column)`). Cell text: `CellFormatter.Format(value, column)` (`src/Squill.Presentation/Results/CellFormatter.cs`).
- Tests: `tests/Squill.Presentation.Tests/Assistant/` (fake provider, preview equals what is sent).

## Design decisions (final)
- New optional constructor parameter `Func<IGridDataSource?>? currentResult = null` (XML doc), passed by `AppComposition` as `() => tab.SelectedResult?.DisplayGrid`.
- New observable properties: `bool IncludeSampleRows` (per request, default `false`, reset to `false` after each `SendAsync` and on `CancelPreview`), `bool CanIncludeSampleRows` (true when `AssistantSettings.SendSampleRows` is on and the current result has at least one column and one row; refreshed in `RefreshAsync` and `PrepareAsync`).
- When `IncludeSampleRows && CanIncludeSampleRows`, `PrepareAsync` passes the column names and the first 5 rows of `DisplayGrid` (what the user sees, filters and sort included) as text through `CellFormatter.Format`; SQL NULL stays `null`. On a Production connection with `Redact()` true, sample rows are **not** sent even when ticked, and `Error` is not set: the preview simply has no sample section (the preview is what is sent, so the user sees it).
- Toggling `IncludeSampleRows` while a preview is shown rebuilds the preview (`PrepareAsync` again), so the shown payload always matches the switch.

## Out of scope
- The heads (P22-06, P22-07), more than 5 rows, choosing columns.

## Tasks
- [x] Tests first (fake provider, `SyntheticGridSource` or a fake `IGridDataSource`): no rows sent by default; setting off + tick -> no rows and `CanIncludeSampleRows` false; setting on + tick -> the preview and the payload received by the fake provider both contain the `Sample rows` section with exactly the first 5 rows; NULL cell; Production connection -> no rows; the tick resets after `SendAsync`; toggling with an open preview rebuilds it.
- [x] Implement in `AssistantViewModel` and `AppComposition`; XML doc on new members.
- [x] UiText: none needed here (labels come with the heads).
- [x] Recipe 2 acceptance.

## Acceptance criteria
- Recipe 2 acceptance ([phase 21 recipe](../phase-21/recipe.md)); the new tests fail before the change; the existing assistant tests stay green unchanged.

## Risks
- Privacy (recipe 6): rows must never be read from the grid unless both switches are on; test it with a grid source that throws on `GetCell`.

## Suggested commit message
Let the AI assistant send sample rows of the current result when the user ticks it
