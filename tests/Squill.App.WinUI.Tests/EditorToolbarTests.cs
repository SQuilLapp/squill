using Squill.App.WinUI.Views;
using Squill.Core;
using Squill.Platform.Storage;
using Squill.Presentation.Localization;
using Squill.Presentation.Query;
using Xunit;

namespace Squill.App.WinUI.Tests;

public class EditorToolbarTests
{
    [Fact]
    public void ParameterRow_needs_a_value_unless_null_is_passed()
    {
        var row = new ParameterRowViewModel("id", null, false);
        Assert.Equal(UiText.Get("editor.valueRequired"), row.Error);
        Assert.True(row.HasError);

        row.Text = "7";
        Assert.Null(row.Error);

        row.Text = "";
        row.IsNull = true;
        Assert.Null(row.Error);
        Assert.False(row.IsValueEnabled);
    }

    [Fact]
    public void ParametersPanel_fills_the_hint_combo_in_code_without_ItemsSource()
    {
        // P21-123: ItemsSource of a collection-expression list throws E_INVALIDARG under Native AOT and killed the app when the panel opened.
        var panel = File.ReadAllText(Path.Combine("Xaml", "ParametersPanel.cs"));
        Assert.DoesNotContain("ItemsSource", panel);
        Assert.Contains("hint.Items.Add", panel);
    }

    [Fact]
    public void ParameterRow_text_variable_shows_a_badge_and_refuses_a_semicolon()
    {
        var row = new ParameterRowViewModel("${t}", "a; b", false);

        Assert.True(row.IsVariable);
        Assert.Equal(UiText.Get("editor.textVariable"), row.Badge);
        Assert.Equal(UiText.Get("editor.variableUnsafe"), row.Error);
        row.Text = "main.t";
        Assert.Null(row.Error);
    }

    [Fact]
    public void HistoryDetail_shows_time_duration_and_known_row_count()
    {
        using var language = UiText.Override(UiLanguage.French);
        var now = new DateTimeOffset(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
        var today = new HistoryEntry(now, Guid.Empty, "select 1", true, 1208, TimeSpan.FromMilliseconds(42));
        var older = new HistoryEntry(now.AddDays(-3), Guid.Empty, "select 1", false, null, TimeSpan.FromSeconds(2.5));

        var first = HistoryFormat.Detail(today, now);
        var second = HistoryFormat.Detail(older, now);

        Assert.StartsWith(now.ToLocalTime().ToString("t", UiText.Culture), first);
        Assert.Contains("42 ms", first);
        Assert.EndsWith("lignes", first);
        Assert.StartsWith(now.AddDays(-3).ToLocalTime().ToString("g", UiText.Culture), second);
        Assert.EndsWith("2,5 s", second);
    }

    [Theory]
    [InlineData(ConnectionEnvironment.None, null)]
    [InlineData(ConnectionEnvironment.Production, "Prod")]
    [InlineData(ConnectionEnvironment.Local, "Local")]
    public void EnvironmentStripe_uses_the_environment_brush_or_nothing(ConnectionEnvironment environment, string? suffix) =>
        Assert.Equal(suffix, ChromeFormat.Environment(environment)?.Suffix);
}
