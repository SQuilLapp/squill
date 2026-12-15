using Squill.Core;
using Squill.Platform.Assistant;
using Squill.Presentation.Assistant;
using Squill.Presentation.Localization;
using Xunit;

namespace Squill.Presentation.Tests.Assistant;

public sealed class AssistantPreviewViewModelTests
{
    private static AssistantPayloadPreview Build(ConnectionEnvironment env, AssistantSettings settings, params AssistantMessage[] history)
    {
        var schema = new SchemaSnapshot(null, [new(null, "orders", TableKind.Table, [new("id", "int", false, true, null)], [], [])]);
        return AssistantContextBuilder.Build(new("explain", "PostgreSQL", "", "select 1", ["orders"], schema, env, false), settings, history);
    }

    [Fact]
    public void Header_NamesTheHostAndTheModel_AndSummaryCountsTheWholeText()
    {
        var preview = Build(ConnectionEnvironment.None, new(Provider: AssistantProviderKind.Anthropic, Model: "claude"));
        var vm = new AssistantPreviewViewModel(preview);
        Assert.Equal(UiText.Format("assistant.preview.header", "api.anthropic.com", "claude"), vm.HeaderText);
        Assert.Equal(UiText.Format("assistant.preview.summary", preview.Characters, preview.EstimatedTokens), vm.SummaryText);
        Assert.Equal("", vm.WarningText);
        Assert.Equal(UiText.Get("assistant.preview.note"), vm.NoteText);
    }

    [Fact]
    public void Production_WarnsWithTheLocalizedText()
    {
        var vm = new AssistantPreviewViewModel(Build(ConnectionEnvironment.Production, new()));
        Assert.Equal(UiText.Get("assistant.preview.production"), vm.WarningText);
    }

    [Fact]
    public void Sections_FollowThePayloadOrder_GroupTheHistory_AndOpenRequestAndSqlOnly()
    {
        var vm = new AssistantPreviewViewModel(Build(ConnectionEnvironment.None, new(), new AssistantMessage("user", "one"), new AssistantMessage("assistant", "two")));
        Assert.Equal(
        [
            UiText.Get("assistant.preview.part.system"),
            UiText.Format("assistant.preview.part.history", 2),
            UiText.Get("assistant.preview.part.database"),
            UiText.Format("assistant.preview.part.schema", 1),
            UiText.Get("assistant.preview.part.sql"),
            UiText.Get("assistant.preview.part.request"),
        ],
        vm.Sections.Select(s => s.Title));
        Assert.Equal([false, false, false, false, true, true], vm.Sections.Select(s => s.IsExpanded));
        Assert.Equal("one\n\ntwo", vm.Sections[1].Text);
    }

    [Fact]
    public void Cli_ShowsTheProgramTheNoteAndTheCommandFirstAndOpen()
    {
        var exe = Environment.ProcessPath!;
        var preview = Build(ConnectionEnvironment.None, new(Provider: AssistantProviderKind.Cli, Model: "sonnet", CliCommand: exe, CliArguments: "-p --model {model}"));
        var vm = new AssistantPreviewViewModel(preview);
        Assert.Equal(UiText.Format("assistant.preview.headerCli", Path.GetFileName(exe), "sonnet"), vm.HeaderText);
        Assert.Equal(UiText.Get("assistant.preview.cliNote"), vm.CliNoteText);
        Assert.Equal(UiText.Get("assistant.preview.part.command"), vm.Sections[0].Title);
        Assert.Equal(preview.CommandLine, vm.Sections[0].Text);
        Assert.Contains("--model sonnet", vm.Sections[0].Text);
        Assert.True(vm.Sections[0].IsExpanded);
        Assert.Equal(UiText.Format("assistant.preview.summary", preview.Text.Length, (preview.Text.Length + 3) / 4), vm.SummaryText);
    }

    [Fact]
    public void Http_HasNoCliNoteAndNoCommandSection()
    {
        var vm = new AssistantPreviewViewModel(Build(ConnectionEnvironment.None, new()));
        Assert.Equal("", vm.CliNoteText);
        Assert.DoesNotContain(vm.Sections, s => s.Title == UiText.Get("assistant.preview.part.command"));
    }
}
