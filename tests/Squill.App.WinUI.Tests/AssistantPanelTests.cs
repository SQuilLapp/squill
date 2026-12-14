using Xunit;

namespace Squill.App.WinUI.Tests;

public class AssistantPanelTests
{
    private static readonly string Code = File.ReadAllText("Xaml/AssistantPanel.cs");

    [Fact]
    public void Panel_draws_the_fix_diff_in_two_linked_ddl_panes_created_lazily()
    {
        Assert.Contains("new DdlPane(sourceSide: true)", Code);
        Assert.Contains("new DdlPane(sourceSide: false)", Code);
        Assert.Contains("_vm.Diff", Code);
        Assert.Contains("Follow(", Code);
        Assert.Contains("_failedPane is null", Code);
    }

    [Fact]
    public void Sample_rows_check_box_is_bound_to_the_view_model_switches()
    {
        Assert.Contains("_vm.IncludeSampleRows = ", Code);
        Assert.Contains("_vm.CanIncludeSampleRows", Code);
        Assert.Contains("assistant.sampleRows", Code);
        Assert.Contains("assistant.sampleRowsTip", Code);
    }

    [Fact]
    public void Panel_binds_no_item_list_and_looks_up_no_brush_in_the_resources()
    {
        Assert.DoesNotContain("ItemsSource", Code);
        Assert.DoesNotContain("Brush\"]", Code);
    }
}
