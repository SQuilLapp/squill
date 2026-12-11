using Xunit;

namespace Squill.App.WinUI.Tests;

public class DBeaverImportDialogTests
{
    private static string Dialog => File.ReadAllText("Xaml/DBeaverImportDialog.cs");

    [Fact]
    public void The_dialog_adds_rows_in_code_and_never_imports_from_enter()
    {
        var code = Dialog;

        Assert.DoesNotContain("ItemsSource", code);
        Assert.Contains("foreach (var row in vm.Rows)", code);
        Assert.Contains("IsEnabled = row.CanSelect", code);
        Assert.Contains("DefaultButton = ContentDialogButton.Close", code);
        Assert.Contains("IsPrimaryButtonEnabled = vm.SelectedCount > 0", code);
        Assert.Contains("vm.ImportCommand.Execute", code);
        Assert.Contains("vm.CloseRequested", code);
    }

    [Fact]
    public void The_menu_and_the_palette_call_the_import_command()
    {
        var chrome = File.ReadAllText("Xaml/MainWindow.Chrome.cs");

        Assert.Contains("\"menu.importDBeaver\"", chrome);
        Assert.Contains("Head(\"app.importDBeaver\", \"palette.action.app.importDBeaver\"", chrome);
        Assert.Contains("ShowDBeaverImportAsync", File.ReadAllText("Xaml/WinUiDialogService.cs"));
    }
}
