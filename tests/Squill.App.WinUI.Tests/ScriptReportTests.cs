using Xunit;

namespace Squill.App.WinUI.Tests;

public class ScriptReportTests
{
    private static string Read(string file) => File.ReadAllText(Path.Combine("Xaml", file));

    [Fact]
    public void Script_button_is_a_split_button_with_the_policy_menu()
    {
        var view = Read("QueryTabView.cs");
        foreach (var text in new[] { "SplitButton _script", "ScriptPolicyMenu.Build", "LoadScriptPolicyAsync", "ScriptReportView", "ResultKind.Script" })
            Assert.Contains(text, view);
        var menu = Read("ScriptPolicyMenu.cs");
        foreach (var text in new[] { "RadioMenuFlyoutItem", "Opening", "SetScriptPolicyCommand", "EffectiveScriptPolicy", "script.onError" })
            Assert.Contains(text, menu);
        Assert.DoesNotContain("ItemsSource", menu);
    }

    [Fact]
    public void Report_rows_are_code_built_and_select_the_statement()
    {
        var code = Read("ScriptReportView.cs");
        foreach (var text in new[] { "SelectRow", "SquillDangerBrush", "SquillFontMono", "HorizontalAlignment.Right", "ScriptStatementStatus.Failed" })
            Assert.Contains(text, code);
        Assert.DoesNotContain("ItemsSource", code);
    }

    [Fact]
    public void Ask_question_is_a_dialog_where_enter_stops()
    {
        var code = Read("ScriptErrorDialog.cs");
        foreach (var text in new[] { "ContentDialog", "ScriptErrorChoice.ContinueAlways", "ScriptErrorChoice.Continue", "ScriptErrorChoice.Stop", "VirtualKey.Enter" })
            Assert.Contains(text, code);
        Assert.Contains("AskScriptErrorAsync", Read("WinUiDialogService.cs"));
    }

    [Fact]
    public void Settings_window_has_the_default_policy_row()
    {
        Assert.Contains("ScriptPolicyBox", Read("SettingsWindow.xaml"));
        Assert.Contains("ScriptErrorPolicy", Read("SettingsWindow.xaml.cs"));
    }
}
