using Xunit;

namespace Squill.App.WinUI.Tests;

public class AssistantDialogsTests
{
    private static readonly string Preview = File.ReadAllText("Xaml/AssistantPreviewDialog.cs");
    private static readonly string Review = File.ReadAllText("Xaml/AssistantReviewDialog.cs");
    private static readonly string Settings = File.ReadAllText("Xaml/SettingsWindow.xaml.cs");
    private static readonly string SettingsXaml = File.ReadAllText("Xaml/SettingsWindow.xaml");

    [Fact]
    public void Preview_dialog_builds_one_expander_per_section_and_cancels_on_enter()
    {
        Assert.Contains("new AssistantPreviewViewModel(preview)", Preview);
        Assert.Contains("model.Sections", Preview);
        Assert.Contains("new Expander", Preview);
        Assert.Contains("model.HeaderText", Preview);
        Assert.Contains("model.SummaryText", Preview);
        Assert.Contains("model.WarningText", Preview);
        Assert.Contains("DefaultButton = ContentDialogButton.Close", Preview);
        Assert.Contains("VirtualKey.Enter", Preview);
    }

    [Fact]
    public void Review_dialog_shows_the_failed_side_as_removed_and_the_fix_as_added_and_applies_the_fix()
    {
        Assert.DoesNotContain("DdlPane", Review);
        Assert.Contains("removed: true", Review);
        Assert.Contains("removed: false", Review);
        Assert.Contains("SquillCellDeletedBrush", Review);
        Assert.Contains("SquillCellAddedBrush", Review);
        Assert.Contains("vm.Apply(fix)", Review);
        Assert.Contains("DefaultButton = ContentDialogButton.Close", Review);
        Assert.Contains("VirtualKey.Enter", Review);
    }

    [Fact]
    public void Settings_page_turns_the_assistant_on_through_the_consent_and_never_toggles_enabled_directly()
    {
        Assert.Contains("TurnOnAsync(ConfirmConsentAsync)", Settings);
        Assert.Contains("TurnOffAsync", Settings);
        Assert.Contains("ApplyPresetAsync", Settings);
        Assert.Contains("PasswordRevealMode=\"Peek\"", SettingsXaml);
        Assert.DoesNotContain("with { Enabled", Settings);
        Assert.DoesNotContain("AssistantEnabled", Settings);
        Assert.Contains("ShowAssistantPage", Settings);
        Assert.True(Settings.IndexOf("NavAppearance.IsChecked = true;", StringComparison.Ordinal) < Settings.IndexOf("ShowAssistantPage();", StringComparison.Ordinal));
    }

    [Fact]
    public void Dialogs_bind_no_item_list()
    {
        Assert.DoesNotContain("ItemsSource", Preview);
        Assert.DoesNotContain("ItemsSource", Review);
        Assert.DoesNotContain("ItemsSource", Settings);
        Assert.DoesNotContain("ItemsSource", SettingsXaml);
    }

    [Fact]
    public void Settings_page_draws_the_cli_rows_and_stores_them_through_update()
    {
        foreach (var name in new[] { "IsCli", "CommandStatusText", "ThirdPartyText", "ToolsWarningText", "DetectCommandAsync", "CliCommand =", "CliArguments =", "CliTimeoutSeconds =" })
            Assert.Contains(name, Settings);
        foreach (var name in new[] { "AssistantCliCommand", "AssistantCliArguments", "AssistantCliTimeout", "assistant.cli.detect", "assistant.cli.timeout" })
            Assert.Contains(name, SettingsXaml);
        Assert.DoesNotContain("Brush\"]", Settings);
    }

    [Fact]
    public void Preview_dialog_shows_the_cli_note()
    {
        Assert.Contains("model.CliNoteText", Preview);
    }
}
