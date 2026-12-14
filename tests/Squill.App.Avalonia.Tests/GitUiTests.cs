using Avalonia.Controls;
using Avalonia.Media;
using Squill.App.Avalonia.Views;
using Squill.Platform.Git;
using Squill.Presentation.Panels;
using Xunit;

namespace Squill.App.Avalonia.Tests;

[Collection("Headless")]
public sealed class GitUiTests
{
    private sealed class FakeGit : IGitClient
    {
        public string? Failure { get; set; }

        public IReadOnlyList<string>? Committed { get; private set; }

        public bool IsAvailable => true;

        public Task<GitStatus?> StatusAsync(string root, CancellationToken ct) => Task.FromResult<GitStatus?>(null);

        public Task<string?> ShowHeadAsync(string path, CancellationToken ct) => Task.FromResult<string?>(null);

        public Task CommitAsync(string root, IReadOnlyList<string> paths, string message, CancellationToken ct)
        {
            if (Failure is not null)
                throw new GitException(Failure);
            Committed = paths;
            return Task.CompletedTask;
        }
    }

    private static GitCommitViewModel Commit(FakeGit git) =>
        new(git, new GitStatus("C:/r", [new GitFileStatus("C:/r/a.sql", 'M'), new GitFileStatus("C:/r/b.sql", '?')]), () => Task.CompletedTask);

    [Fact]
    public async Task DiffView_ShowsTheUnifiedText() =>
        await Headless.Session.Dispatch(() =>
        {
            var view = new GitDiffView { DataContext = new GitDiffViewModel("C:/r/a.sql", "a vs HEAD", "one\ntwo\n", "one\nthree\n") };
            Assert.True(view.Text.IsReadOnly);
            Assert.Contains("- two", view.Text.Text, StringComparison.Ordinal);
            Assert.Contains("+ three", view.Text.Text, StringComparison.Ordinal);
            Assert.Contains("  one", view.Text.Text, StringComparison.Ordinal);
        }, TestContext.Current.CancellationToken);

    [Fact]
    public async Task CommitWindow_NeedsAMessage_ThenCommitsTheCheckedFiles() =>
        await Headless.Session.Dispatch(async () =>
        {
            var git = new FakeGit();
            var vm = Commit(git);
            var window = new GitCommitWindow(vm);
            Assert.False(window.CommitButton.IsEnabled);

            window.MessageBox.Text = "fix";
            Assert.True(window.CommitButton.IsEnabled);
            vm.Items[1].IsChecked = false;
            await window.CommitAsync();

            Assert.Equal(["C:/r/a.sql"], git.Committed);
            Assert.True(vm.IsDone);
        }, TestContext.Current.CancellationToken);

    [Fact]
    public async Task CommitWindow_GitRefuses_ShowsTheErrorAndStaysOpen() =>
        await Headless.Session.Dispatch(async () =>
        {
            var vm = Commit(new FakeGit { Failure = "hook-says-no" });
            var window = new GitCommitWindow(vm);
            window.MessageBox.Text = "m";

            await window.CommitAsync();

            Assert.True(window.ErrorText.IsVisible);
            Assert.Contains("hook-says-no", window.ErrorText.Text, StringComparison.Ordinal);
            Assert.False(vm.IsDone);
        }, TestContext.Current.CancellationToken);

    [Fact]
    public void LetterConverters_MapTheStatusLetters()
    {
        Assert.Equal("M", FilesView.LetterText.Convert('M', typeof(string), null, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("", FilesView.LetterText.Convert(null, typeof(string), null, System.Globalization.CultureInfo.InvariantCulture));
    }
}
