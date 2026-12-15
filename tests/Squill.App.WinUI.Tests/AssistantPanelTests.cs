using Xunit;

namespace Squill.App.WinUI.Tests;

public class AssistantPanelTests
{
    private static readonly string Code = File.ReadAllText("Xaml/AssistantPanel.cs");
    private static readonly string Tab = File.ReadAllText("Xaml/QueryTabView.cs");
    private static readonly string Window = File.ReadAllText("Xaml/MainWindow.xaml.cs");
    private static readonly string Icons = File.ReadAllText("Styles/Icons.xaml");

    [Fact]
    public void Panel_draws_the_fix_diff_in_two_linked_ddl_panes_created_lazily_under_the_proposal_card()
    {
        Assert.Contains("new DdlPane(sourceSide: true)", Code);
        Assert.Contains("new DdlPane(sourceSide: false)", Code);
        Assert.Contains("_vm.Diff", Code);
        Assert.Contains("Follow(", Code);
        Assert.Contains("_failedPane is null", Code);
        Assert.Contains("assistant.proposedFix", Code);
        Assert.Contains("FixProposal", Code);
    }

    [Fact]
    public void Sample_rows_chip_toggles_the_view_model_switch()
    {
        Assert.Contains("_vm.IncludeSampleRows = ", Code);
        Assert.Contains("_vm.CanIncludeSampleRows", Code);
        Assert.Contains("assistant.chip.sampleRows", Code);
        Assert.Contains("assistant.sampleRowsTip", Code);
        Assert.DoesNotContain("CheckBox", Code);
    }

    [Fact]
    public void Panel_binds_no_item_list_and_looks_up_no_brush_in_the_resources()
    {
        Assert.DoesNotContain("ItemsSource", Code);
        Assert.DoesNotContain("Brush\"]", Code);
    }

    [Fact]
    public void Panel_reads_the_conversation_state_of_the_view_model()
    {
        foreach (var member in new[] { "Entries", "ProviderText", "StatusText", "ContextChipText", "FixProposal", "CanFix", "IsReady", "IsProduction", "DisabledReason" })
            Assert.Contains("_vm." + member, Code);
        foreach (var key in new[] { "assistant.setUp", "assistant.newConversation", "assistant.working", "assistant.chip.production", "assistant.input", "assistant.send" })
            Assert.Contains(key, Code);
    }

    [Fact]
    public void Input_is_multi_line_and_only_ctrl_enter_builds_the_preview()
    {
        Assert.Contains("AcceptsReturn = true", Code);
        Assert.Contains("VirtualKey.Control", Code);
        Assert.Contains("VirtualKey.Enter", Code);
        Assert.Contains("PreviewKeyDown", Code);
    }

    [Fact]
    public void Query_tab_docks_the_panel_in_a_column_with_a_splitter_that_writes_the_shared_width()
    {
        Assert.Contains("new Splitter(true) { ResizeBefore = false", Tab);
        Assert.Contains("state.Width = size", Tab);
        Assert.Contains("assistant.toggleTip", Tab);
        Assert.Contains("assistant.fixWithAi", Tab);
        Assert.Contains("SquillIconSparkle", Tab);
        Assert.DoesNotContain("new StackPanel { Children = { _conflict, _parameters, _assistant } }", Tab);
    }

    [Fact]
    public void Toggle_shortcut_and_sparkle_icon_exist()
    {
        Assert.Contains("\"assistant.toggle\"", Window);
        Assert.Contains("x:Key=\"SquillIconSparkle\"", Icons);
    }
}
