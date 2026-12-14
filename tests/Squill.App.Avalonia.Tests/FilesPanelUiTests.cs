using System.ComponentModel;
using Avalonia.Controls;
using Squill.App.Avalonia.Editors;
using Squill.App.Avalonia.Views;
using Squill.Data;
using Squill.Platform;
using Squill.Presentation;
using Squill.Presentation.Localization;
using Squill.Presentation.Panels;
using Xunit;

namespace Squill.App.Avalonia.Tests;

[Collection("Headless")]
public sealed class FilesPanelUiTests
{
    private static readonly string[] FileMenuKeys = ["file.openTitle", "files.favorite", "files.rename", "files.delete", "files.reveal"];

    [Fact]
    public async Task RailAndSidebar_HaveTheFilesPanel_AndTheMenuFollowsTheNode()
    {
        var dir = Path.Combine(Path.GetTempPath(), "squill-files-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            await Headless.Session.Dispatch(() =>
            {
                var services = AppComposition.Create(new TestPlatform(new ProviderRegistry()), new AppPaths(dir));
                var window = new MainWindow { DataContext = services.Workspace };
                window.Attach(services, dir);
                Assert.NotNull(window.FindControl<RadioButton>("RailFiles"));
                var panel = window.FindControl<SidebarView>("Sidebar")!.FindControl<FilesView>("FilesPanel")!;
                Assert.False(panel.IsVisible);
                Assert.Same(services.Files, panel.DataContext);

                var file = new ScriptNode(Path.Combine(dir, "a.sql"), false, null);
                var menu = new ContextMenu { DataContext = file };
                panel.OnMenuOpening(menu, new CancelEventArgs());
                string[] git = services.Files.IsGitAvailable ? ["git.compare", "git.commit"] : [];
                Assert.Equal(
                    FileMenuKeys.Take(1).Concat(git).Concat(FileMenuKeys.Skip(1)).Select(UiText.Get),
                    menu.Items.OfType<MenuItem>().Select(i => (string?)i.Header));

                var folder = new ScriptNode(dir, true, null) { IsFavorite = true };
                menu = new ContextMenu { DataContext = folder };
                panel.OnMenuOpening(menu, new CancelEventArgs());
                Assert.Contains(menu.Items.OfType<MenuItem>(), i => (string?)i.Header == UiText.Get("files.unfavorite"));
                Assert.Contains(menu.Items.OfType<MenuItem>(), i => (string?)i.Header == UiText.Get("files.newFolder"));
                return Task.CompletedTask;
            }, TestContext.Current.CancellationToken);
        }
        finally
        {
            try
            {
                Directory.Delete(dir, true);
            }
            catch (IOException)
            {
            }
        }
    }

    [Fact]
    public async Task Editor_SetBookmarks_AcceptsLinesAndIgnoresOutOfRange() =>
        Assert.Null(await Record.ExceptionAsync(() => Headless.Session.Dispatch(() =>
        {
            var editor = new AvaloniaSqlEditor { Text = "a\nb\nc" };
            editor.SetBookmarks([1, 3, 9]);
            editor.SetBookmarks([]);
        }, TestContext.Current.CancellationToken)));
}
