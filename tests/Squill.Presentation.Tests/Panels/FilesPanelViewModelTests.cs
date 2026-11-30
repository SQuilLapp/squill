using Squill.Platform.Files;
using Squill.Platform.Settings;
using Squill.Presentation.Panels;
using Squill.Presentation.Refactoring;
using Xunit;

namespace Squill.Presentation.Tests.Panels;

public sealed class FilesPanelViewModelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"squill-filespanel-{Guid.NewGuid():N}");
    private readonly PanelsHost _host = new();
    private readonly MemorySettings _settings = new();
    private readonly FakeShell _shell = new();
    private readonly FilesPanelViewModel _panel;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public FilesPanelViewModelTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "root", "sub"));
        File.WriteAllText(Path.Combine(_dir, "root", "b.sql"), "select 1");
        File.WriteAllText(Path.Combine(_dir, "root", "a.sql"), "select 2");
        File.WriteAllText(Path.Combine(_dir, "root", "notes.txt"), "x");
        File.WriteAllText(Path.Combine(_dir, "root", "sub", "deep.sql"), "select 3");
        _settings.Value = AppSettings.Default with { ScriptFolders = [Path.Combine(_dir, "root")] };
        _panel = new FilesPanelViewModel(_settings, _shell, _host.Workspace, _host.Dialogs, Path.Combine(_dir, "default"));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
        }
    }

    private string P(params string[] parts) => Path.Combine([_dir, "root", .. parts]);

    private ScriptNode Root => Assert.Single(_panel.Roots);

    [Fact]
    public async Task Load_Folder_ListsFoldersFirstThenSqlFilesOnly()
    {
        await _panel.LoadAsync(Ct);

        Assert.Equal(["sub", "a.sql", "b.sql"], Root.Children.Select(c => c.Name));
        Assert.False(Root.Children[0].IsLoaded);
        _panel.Expand(Root.Children[0]);
        Assert.Equal(["deep.sql"], Root.Children[0].Children.Select(c => c.Name));
    }

    [Fact]
    public async Task Load_NeverConfigured_CreatesTheDefaultFolderOnce()
    {
        _settings.Value = AppSettings.Default;

        await _panel.LoadAsync(Ct);

        Assert.True(Directory.Exists(Path.Combine(_dir, "default")));
        Assert.Equal([Path.Combine(_dir, "default")], _settings.Value.ScriptFolders);
        Directory.Delete(Path.Combine(_dir, "default"));

        await _panel.LoadAsync(Ct);

        Assert.False(Directory.Exists(Path.Combine(_dir, "default")));
        Assert.Empty(_panel.Roots);
    }

    [Fact]
    public async Task Filter_Text_ListsMatchingFilesOfAllFolders()
    {
        await _panel.LoadAsync(Ct);

        _panel.Filter = "DEEP";

        Assert.True(_panel.HasFilter);
        Assert.Equal([P("sub", "deep.sql")], _panel.Matches.Select(m => m.Path));
        _panel.Filter = "";
        Assert.Empty(_panel.Matches);
    }

    [Fact]
    public async Task NewFile_Name_CreatesTheFileWithTheExtension()
    {
        await _panel.LoadAsync(Ct);
        _host.Dialogs.PromptResult = "c";

        await _panel.NewFileCommand.ExecuteAsync(Root);

        Assert.True(File.Exists(P("c.sql")));
        Assert.Contains(Root.Children, c => c.Name == "c.sql");
    }

    [Fact]
    public async Task NewFolderAndFile_BadOrTakenName_ReportAnError()
    {
        await _panel.LoadAsync(Ct);
        _host.Dialogs.PromptResult = "a.sql";
        await _panel.NewFileCommand.ExecuteAsync(Root);
        _host.Dialogs.PromptResult = "x/y";
        await _panel.NewFolderCommand.ExecuteAsync(Root);

        Assert.Equal(2, _host.Dialogs.Errors.Count);
        Assert.False(Directory.Exists(P("x")));
    }

    [Fact]
    public async Task NewFolder_Name_CreatesIt()
    {
        await _panel.LoadAsync(Ct);
        _host.Dialogs.PromptResult = "more";

        await _panel.NewFolderCommand.ExecuteAsync(Root);

        Assert.True(Directory.Exists(P("more")));
    }

    [Fact]
    public async Task Rename_File_MovesItAndKeepsTheFavorite()
    {
        await _panel.LoadAsync(Ct);
        await _panel.ToggleFavoriteCommand.ExecuteAsync(Root.Children[1]);
        _host.Dialogs.PromptResult = "z";

        await _panel.RenameCommand.ExecuteAsync(Root.Children[1]);

        Assert.True(File.Exists(P("z.sql")));
        Assert.False(File.Exists(P("a.sql")));
        Assert.Equal([P("z.sql")], _settings.Value.FavoriteScripts);
        Assert.Equal([P("z.sql")], _panel.Favorites.Select(f => f.Path));
    }

    [Fact]
    public async Task Delete_Confirmed_SendsToTheRecycleBinNeverDeletesItself()
    {
        await _panel.LoadAsync(Ct);

        await _panel.DeleteCommand.ExecuteAsync(Root.Children[1]);

        Assert.Equal([P("a.sql")], _shell.Trashed);
        Assert.True(File.Exists(P("a.sql")));
    }

    [Fact]
    public async Task Delete_Refused_DoesNothing()
    {
        await _panel.LoadAsync(Ct);
        _host.Dialogs.ConfirmResult = false;

        await _panel.DeleteCommand.ExecuteAsync(Root.Children[1]);

        Assert.Empty(_shell.Trashed);
    }

    [Fact]
    public async Task Favorites_Toggle_PinsAndUnpins()
    {
        await _panel.LoadAsync(Ct);

        await _panel.ToggleFavoriteCommand.ExecuteAsync(Root.Children[2]);

        Assert.Equal([P("b.sql")], _panel.Favorites.Select(f => f.Path));
        Assert.True(Root.Children[2].IsFavorite);
        await _panel.ToggleFavoriteCommand.ExecuteAsync(_panel.Favorites[0]);
        Assert.Empty(_panel.Favorites);
        Assert.Empty(_settings.Value.FavoriteScripts!);
    }

    [Fact]
    public async Task AddAndRemoveFolder_UpdateTheSettings()
    {
        await _panel.LoadAsync(Ct);
        _host.Dialogs.PromptResult = P("sub");

        await _panel.AddFolderCommand.ExecuteAsync(null);

        Assert.Equal(2, _panel.Roots.Count);
        Assert.Equal(2, _settings.Value.ScriptFolders!.Count);
        await _panel.RemoveFolderCommand.ExecuteAsync(_panel.Roots[1]);
        Assert.Single(_settings.Value.ScriptFolders!);
        Assert.True(Directory.Exists(P("sub")));
        _host.Dialogs.PromptResult = P("missing");
        await _panel.AddFolderCommand.ExecuteAsync(null);
        Assert.Single(_host.Dialogs.Errors);
    }

    [Fact]
    public async Task Folder_MoreThanTheCap_ListsTheCapAndShowsANotice()
    {
        var big = P("big");
        Directory.CreateDirectory(big);
        for (var i = 0; i < 5001; i++)
            File.WriteAllBytes(Path.Combine(big, $"f{i}.sql"), []);
        await _panel.LoadAsync(Ct);

        var node = Root.Children.Single(c => c.Name == "big");
        _panel.Expand(node);

        Assert.Equal(5000, node.Children.Count);
        Assert.NotNull(node.Notice);
    }

    [Fact]
    public async Task Open_FileOnAConnection_OpensATabAndRenameOfAnOpenFileIsRefused()
    {
        await _host.ConnectAsync();
        await _panel.LoadAsync(Ct);

        await _panel.OpenCommand.ExecuteAsync(Root.Children[1]);

        Assert.Equal(P("a.sql"), _host.Workspace.ActiveTab?.FilePath);
        _host.Dialogs.PromptResult = "other";
        await _panel.RenameCommand.ExecuteAsync(Root.Children[1]);
        Assert.True(File.Exists(P("a.sql")));
        Assert.Single(_host.Dialogs.Errors);
    }

    [Fact]
    public async Task RenameSource_DirtyOpenFileIsEditedInItsTabOthersOnDisk()
    {
        await _host.ConnectAsync();
        await _host.Workspace.OpenScriptFileAsync(P("a.sql"), Ct);
        var tab = _host.Workspace.ActiveTab!;
        tab.Editor.Text = "select 2 -- edited";
        var source = new ScriptFilesRenameSource([P()], [tab]);

        var documents = await source.ListAsync(Ct);

        Assert.Equal(3, documents.Count);
        var open = documents.Single(d => d.Label == tab.Title);
        Assert.Equal("select 2 -- edited", open.Text);
        await open.SaveAsync("select 9", Ct);
        Assert.Equal("select 9", tab.Editor.Text);
        Assert.Equal("select 2", File.ReadAllText(P("a.sql")));
        var onDisk = documents.Single(d => d.Label == "b.sql");
        await onDisk.SaveAsync("select 7", Ct);
        Assert.Equal("select 7", File.ReadAllText(P("b.sql")));
    }

    private sealed class MemorySettings : ISettingsStore
    {
        public AppSettings Value { get; set; } = AppSettings.Default;

        public ValueTask<AppSettings> LoadAsync(CancellationToken ct) => ValueTask.FromResult(Value);

        public ValueTask SaveAsync(AppSettings settings, CancellationToken ct)
        {
            Value = settings;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeShell : IFileShell
    {
        public List<string> Trashed { get; } = [];

        public void Trash(string path) => Trashed.Add(path);

        public void Reveal(string path)
        {
        }
    }
}
