using Xunit;

namespace Squill.Presentation.Tests.Safety;

public sealed class WritePathScanTests
{
    // Files that open a write scope or ask the write confirmation; each must refuse read-only engines first.
    private static readonly string[] WriteFiles =
    [
        "Compare/DataCompareViewModel.cs",
        "Compare/SchemaCompareViewModel.cs",
        "Designer/TableDesignerViewModel.cs",
        "Editing/EditCommitter.cs",
        "Editing/ResultEditorViewModel.cs",
        "Import/ImportRunner.cs",
        "Refactoring/RenameRefactoringViewModel.cs",
        "Restore/RestoreDialogViewModel.cs",
        "Security/SecurityViewModel.cs",
        "Workspace/WorkspaceViewModel.cs",
    ];

    // The only files allowed without their own check, with the reason.
    private static readonly Dictionary<string, string> Exempt = new()
    {
        ["Editing/EditCommitter.cs"] = "its first statement is SqlRunner.BeginScopeAsync, which throws on a read-only engine",
        ["Restore/RestoreDialogViewModel.cs"] = "no restore tool exists for a read-only engine",
    };

    [Fact]
    public void Every_write_path_checks_the_read_only_engine()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "Squill.slnx")))
            root = Path.GetDirectoryName(root);
        Assert.NotNull(root);

        var src = Path.Combine(root, "src", "Squill.Presentation");
        var found = new List<string>();
        var ungated = new List<string>();
        foreach (var file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(src, file).Replace('\\', '/');
            if (rel.StartsWith("obj/", StringComparison.Ordinal) || rel.StartsWith("bin/", StringComparison.Ordinal)
                || rel is "Sessions/SqlRunner.cs" or "Safety/ProductionRequestBuilder.cs")
                continue;
            var text = File.ReadAllText(file);
            if (!text.Contains("SqlRunner.BeginScopeAsync(", StringComparison.Ordinal) && !text.Contains("ProductionRequestBuilder.ConfirmWriteAsync(", StringComparison.Ordinal))
                continue;
            found.Add(rel);
            if (!Exempt.ContainsKey(rel) && !text.Contains("ReadOnlyEngine.Reason(", StringComparison.Ordinal))
                ungated.Add(rel);
        }

        Assert.Equal(WriteFiles, found.Order(StringComparer.Ordinal));
        Assert.True(ungated.Count == 0, "Write path without a ReadOnlyEngine.Reason check: " + string.Join(", ", ungated));
    }
}
