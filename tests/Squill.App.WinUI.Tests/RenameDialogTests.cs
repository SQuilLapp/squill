using Xunit;

namespace Squill.App.WinUI.Tests;

public class RenameDialogTests
{
    private static string Read(string file) => File.ReadAllText(Path.Combine("Xaml", file));

    [Fact]
    public void Dialog_is_a_window_with_a_preview_list_and_enter_only_refreshes()
    {
        var code = Read("RenameWindow.cs");
        foreach (var text in new[] { "RenamePreviewRows.Flatten", "RefreshPreviewAsync", "ApplyAsync", "ListView", "VirtualKey.Enter", "VirtualKey.Escape", "ModalWindow.Place", "RenameDatabaseObject", "Scopes" })
            Assert.Contains(text, code);
        Assert.DoesNotContain("ItemsSource", code);
        Assert.DoesNotContain("ContentDialog", code);
    }

    [Fact]
    public void Dialog_is_reachable_from_the_explorer_menu_the_editor_and_the_designer()
    {
        Assert.Contains("RenameCommand", Read("SidebarView.xaml.cs"));
        Assert.Contains("rename.menu", Read("SidebarView.xaml.cs"));
        Assert.Contains("VirtualKey.F6", Read("QueryTabView.cs"));
        Assert.Contains("RenameCommand", Read("QueryTabView.cs"));
        Assert.Contains("RenameColumnCommand", Read("TableDesignerView.xaml.cs"));
        Assert.Contains("ShowRenameAsync", Read("WinUiDialogService.cs"));
    }
}
