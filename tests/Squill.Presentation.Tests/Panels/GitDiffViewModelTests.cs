using Squill.Presentation.Panels;
using Xunit;

namespace Squill.Presentation.Tests.Panels;

public sealed class GitDiffViewModelTests
{
    [Fact]
    public void UnifiedText_PrefixesRemovedAddedAndSameLines()
    {
        var diff = new GitDiffViewModel("a.sql", "a vs HEAD", "one\ntwo\nfour\n", "one\nthree\nfour\nfive\n");

        var lines = diff.UnifiedText.Split('\n');

        Assert.Contains("  one", lines);
        Assert.Contains("- two", lines);
        Assert.Contains("+ three", lines);
        Assert.Contains("  four", lines);
        Assert.Contains("+ five", lines);
    }

    [Fact]
    public void Workspace_OpenGitDiff_ReplacesTheTabOfTheSameFile_AndCloseSelectsTheNeighbour()
    {
        var workspace = new PanelsHost().Workspace;
        var first = new GitDiffViewModel("a.sql", "a", "x", "y");
        var other = new GitDiffViewModel("b.sql", "b", "x", "y");
        var again = new GitDiffViewModel("a.sql", "a", "x", "z");

        workspace.OpenGitDiff(first);
        workspace.OpenGitDiff(other);
        workspace.OpenGitDiff(again);

        Assert.Equal([other, again], workspace.GitDiffs);
        Assert.Same(again, workspace.ActiveGitDiff);

        workspace.CloseGitDiffCommand.Execute(again);

        Assert.Equal([other], workspace.GitDiffs);
        Assert.Same(other, workspace.ActiveGitDiff);
    }
}
