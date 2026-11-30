# P21-38 - WinUI and Avalonia: Git status marks, diff tab and commit dialog

Status: in progress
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
- [ ] Drive both exes (recipe 3) on a temp repository: NOT done yet.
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
- Verified: both solutions build with 0 warnings, all tests green. AOT publish and driving the two exes on a temp repository were NOT done, so the card stays `in progress`.
