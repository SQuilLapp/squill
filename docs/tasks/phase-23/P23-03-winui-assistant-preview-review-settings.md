# P23-03 - WinUI: Yaapic-style preview, fix review dialog and the turn-on flow in settings

Status: todo
Depends on: P23-02

## Goal
Finish the WinUI side of the Yaapic design: the "Review what will be sent" dialog laid out as Yaapic's (`D:\yaapic\docs\screenshots\m9-ai\preview-*.png`): header line, one expander per part, bold summary), the fix proposal reviewed in a dialog with the diff (`review-script-*.png`), and the AI settings page reorganised around a status line with `Turn on` / `Turn off`, a consent dialog (`consent-*.png`) and provider presets (`settings-*.png`). The settings stay a page of SQuilL's Settings window (open question 1); the panel's gear and `Set up...` open the window on that page.

Exists today (checked in the code):
- `src/Squill.App.WinUI/Views/AssistantPreviewDialog.cs`: `ContentDialog` with the Production warning, a size line, one read-only mono `TextBox` with the whole text, the note, `Send` (primary, not default) and `Cancel`; `Enter` cancels.
- `src/Squill.App.WinUI/Views/SettingsWindow.xaml` lines ~119 and 256-325 (`NavAssistant`, `PageAssistant`: enable `ToggleSwitch`, provider `ComboBox`, base URL, model, key `PasswordBox` with save / remove, key state, privacy rows, sample rows switch, max tables `NumberBox`, `Test`), `SettingsWindow.xaml.cs` (`OnAssistantChanged`, `OnAssistantKeySave`, `OnAssistantTest`, page switch at line ~242); opened by `MainWindow.OnSettingsClicked` (line ~156) with no page argument.
- After P23-02: the proposal card holds the two `DdlPane`s and `Apply fix`; `AssistantPanel.OpenSettings` hook.
- After P23-01: `AssistantPreviewViewModel`, `AssistantSettingsViewModel.TurnOnAsync` / `TurnOffAsync` / `Presets` / `SelectedPreset` / `ApplyPresetAsync` / `StatusText` / `ErrorText`, `AssistantConsent`.

## Design decisions (final)
- **Preview dialog** (rebuilt from `AssistantPreviewViewModel`, still a `ContentDialog`, max width 760, content width 680, scroll max height 480): title `assistant.preview.title`; `WarningText` first in SemiBold `SquillDangerBrush` (SQuilL rule, kept); `HeaderText` SemiBold; one `Expander` per section (header = title, content = read-only mono `TextBox`, `AcceptsReturn` set before `Text`, no wrap, height 160, horizontal and vertical scroll), expanded as the view-model says; `SummaryText` SemiBold; `NoteText` 12 px `SquillFg3Brush`. Buttons: `Send` with `PrimaryButtonStyle`, `Cancel` with the default style (Yaapic's two accent buttons are a known Yaapic defect, not copied); `DefaultButton = Close`, `Enter` cancels (kept). No checkbox per part. Expanders are added in code (no `ItemsSource`).
- **Fix review dialog** (`Views/AssistantReviewDialog.cs`, new, code-built `ContentDialog`): title `assistant.review.title`; two column headers `assistant.review.failed` / `assistant.proposedFix` (12 px `SquillFg2Brush`) over the two linked `DdlPane`s moved out of the proposal card (height up to 12 rows, then scroll); buttons `assistant.apply` (`PrimaryButtonStyle`, calls `Apply(FixProposal)`, closes) and `Cancel`; default `Close`; `Enter` cancels. Check the diff marks read the right way (failed side = removed, fix side = added); the P22-07 Done notes say they read reversed: if so, swap `sourceSide` or the `LineDiff.Align` argument order here and add a test. The proposal card keeps title, SQL and a `Review...` button (`assistant.review`) only.
- **Settings page** (`PageAssistant`, same `RowTitleStyle` / `RowDescStyle` rows as the other pages): 1. status row: `StatusText` with `Turn on` (`PrimaryButtonStyle`) or `Turn off`, replacing the enable switch and the `enableTitle` / `enableDesc` texts; `ErrorText` under it in `SquillDangerBrush`. 2. provider `ComboBox` listing `Presets` by name (items added in code), selection calls `ApplyPresetAsync`, a hand-edited base URL shows `Custom`; base URL; model. 3. API key: `PasswordBox` with `PasswordRevealMode = Peek` (Yaapic's eye icon), `Save key` / `Remove key`, key state, description; hidden for a local URL (Yaapic hides it when no key is needed). 4. privacy rows (unchanged). 5. `Test` (unchanged flow: its own preview dialog first). `Turn on` calls `TurnOnAsync` with a function that shows the consent as a `ContentDialog` on the Settings window's own `XamlRoot` (title, body in a read-only wrapped `TextBlock` inside a `ScrollViewer` max height 360, primary `assistant.settings.turnOn`, close `dialog.cancel`, default `Close`).
- **Open on the AI page**: `SettingsWindow` gets an optional initial page argument; `AssistantPanel.OpenSettings` and the new head palette action `assistant.settings` (registered with `Head(...)` in `MainWindow.Chrome.cs`, title `palette.action.assistant.settings`) open it on `NavAssistant`; after the window closes, the active tab's assistant refreshes (existing line ~162).
- Reused vs reimplemented: layout ideas and the consent structure come from Yaapic's `AiPreviewDialog.xaml`, `ProposalReviewDialog.xaml`, `AiSettingsDialog.xaml` and `AiConsentText`; all code is SQuilL's (code-built dialogs, `UiText`), no file or asset copied.

## Out of scope
- Avalonia (P23-05). A settings dialog separate from the Settings window, `Load models`, cost and token limits, `Contact host?` before the test (open questions 1 and 6).

## Tasks
- [ ] Tests first (source scan, `tests/Squill.App.WinUI.Tests/AssistantPanelTests.cs` and a new `AssistantDialogsTests.cs`): the preview dialog reads `AssistantPreviewViewModel` (`Sections`, `HeaderText`, `SummaryText`, `WarningText`), builds `Expander`s in code, keeps `DefaultButton = ContentDialogButton.Close` and the `Enter` handler; the review dialog creates the two `DdlPane`s and calls `Apply`; the panel no longer creates `DdlPane`s and uses `assistant.review`; `SettingsWindow` uses `TurnOnAsync`, `TurnOffAsync`, `ApplyPresetAsync`, `PasswordRevealMode`, and no longer toggles `Enabled` directly; no `ItemsSource` in any of these files.
- [ ] Implement. Keep the catalog keys the Avalonia head still reads (`assistant.preview.size`, `assistant.settings.enableTitle`, `assistant.settings.enableDesc`); P23-05 removes them.
- [ ] Recipe 3 drive on the published exe with the fake server: settings page off (status `Off`, `Turn on`), `Turn on` without model (error text), with a model and no key on a remote preset (error text), Ollama preset on `localhost` (key row hidden), consent dialog (remote wording and local wording), `Cancel` keeps it off, `Turn on` turns it on, `Turn off`; preview of a Generate on a SQLite connection (sections, summary, `Enter` cancels with no request in the log, `Send` sends exactly one); preview on a Production profile (warning line, `Sample rows` absent); fix review (`Review...`, both panes, `Apply fix` replaces the statement as one undo step, `Cancel` leaves it). Dark English and light French; compare with Yaapic's `preview-*`, `review-script-*`, `consent-*`, `settings-*` PNGs and note what differs.
- [ ] Recipe 2 and 3 acceptance (WinUI).

## Acceptance criteria
- `rtk dotnet build Squill.Windows.slnx -c Release -warnaserror` 0 warnings, tests green, `eng/check-aot-warnings.ps1 -Head WinUI` baseline only, drive steps seen or written `not driven (<why>)`.

## Risks
- WinUI shows one `ContentDialog` per `XamlRoot` at a time: the consent belongs to the Settings window's root, the preview and the review to the main window's root; the test button's preview from the Settings window must keep using the Settings window's root, as today.

## Open points (defaults)
- None beyond the phase open questions.

## Suggested commit message
Show the WinUI AI preview in sections, review a fix in a dialog and turn the assistant on with a consent
