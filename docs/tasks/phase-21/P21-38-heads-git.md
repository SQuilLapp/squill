# P21-38 - WinUI and Avalonia: Git status marks, diff tab and commit dialog

Status: done
Depends on: P21-37, P21-35, P21-36

## Goal
Show the P21-37 Git features in both heads.

Exists today: the side-by-side DDL diff of the schema compare view (both heads, P18-09, P18-10).

## Design decisions (final)
- Status letter at the right of each Files panel row (token colours: modified accent, added success, untracked muted).
- Diff tab: reuse the compare view's side-by-side diff control if it can be extracted without changing the compare view's behaviour; otherwise a unified diff in a read-only mono text view (record which).
- Commit dialog: check list, message box, `Commit` / `Cancel`; `Enter` in the message adds a line, `Ctrl+Enter` commits.
- One card for both heads.

## Out of scope
- Anything beyond P21-37.

## Tasks
- [x] Head tests (Avalonia headless: diff view, commit window, menu keys; Presentation: unified text, open/close of the diff tab).
- [x] Drive both exes (recipe 3) on a temp repository (Dark theme).
- [x] README line, `CHANGELOG.md` line.

## Acceptance criteria
- Recipe 2 and 3 acceptance for both heads.

## Risks
- Extracting the diff control may touch the compare views: re-run their tests.

## Open points (defaults)
- None.

## Suggested commit message
Show Git status, diff and commit in both heads

## Done notes
- Diff tab: not extracted from the compare view (it is built inline in `SchemaCompareView`); a unified diff in a read-only mono text view (`GitDiffViewModel.UnifiedText`, `GitDiffView` in each head). `WorkspaceViewModel.OpenGitDiff` / `CloseGitDiffCommand` / `ActiveGitDiff`; tab strip and area wired in both heads.
- Status letter at the right of each row (accent M, success A, danger D, muted ?); `Compare with HEAD` (files) and `Commit...` (any row) in the context menu when git is available; marks refresh on panel focus, on load and on script save (`WatchSaves`).
- Commit dialog: Avalonia `GitCommitWindow`, WinUI `GitCommitDialog` (ContentDialog); `Ctrl+Enter` commits, `Enter` adds a line, Git error shown inline.
- Verified: both solutions build with 0 warnings, all tests green, WinUI and Avalonia AOT publish (baseline IL2104/IL3053 warnings only).
- Driven (published exes, Dark theme, temp Git repo with modified, untracked and clean files): `M` and `?` letters in both Files panels; `Compare with HEAD` opens the diff tab in both; commit dialog in both: Commit disabled until a message exists, `Ctrl+Enter` commits only the checked files, the letters clear after the commit, a Git error (locked index, failing signing) is shown inline and the dialog stays open; WinUI `Cancel` closes. NOT driven: Light theme, Avalonia `Cancel` button (headless tests cover it).
- Defects found while driving and fixed: (1) WinUI `Ctrl+Enter` only added a line (the multi-line TextBox consumed `KeyDown`; now `PreviewKeyDown`); (2) WinUI status letters never cleared (`x:Bind` skips the update when a `char?` becomes `null`; rows now bind the non-nullable `ScriptNode.GitMark`); (3) Avalonia diff tab used a proportional font and centred the text (mono font is now bound as a resource, content aligned to the top); (4) Avalonia Commit button stayed disabled after a Git error (now follows `CommitCommand.CanExecuteChanged`); the message box text is top-aligned too.
