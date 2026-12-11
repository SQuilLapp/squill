using Squill.Presentation.Localization;
using Squill.Presentation.Query;
using Xunit;

namespace Squill.Presentation.Tests.Query;

public sealed class ResultHeaderTextTests
{
    [Fact]
    public void Pending_English()
    {
        using var _ = UiText.Override(UiLanguage.English);
        Assert.Equal("No pending changes", ResultHeaderText.Pending(0));
        Assert.Equal("1 pending change", ResultHeaderText.Pending(1));
        Assert.Equal("5 pending changes", ResultHeaderText.Pending(5));
    }

    [Fact]
    public void Pending_French()
    {
        using var _ = UiText.Override(UiLanguage.French);
        Assert.Equal("Aucune modification en attente", ResultHeaderText.Pending(0));
        Assert.Equal("1 modification en attente", ResultHeaderText.Pending(1));
        Assert.Equal("5 modifications en attente", ResultHeaderText.Pending(5));
    }

    [Fact]
    public void PrimaryKey_JoinsColumns()
    {
        using var _ = UiText.Override(UiLanguage.English);
        Assert.Equal("primary key: id", ResultHeaderText.PrimaryKey(["id"]));
        Assert.Equal("primary key: a, b", ResultHeaderText.PrimaryKey(["a", "b"]));
    }

    [Fact]
    public void WithShortcut_AppendsOnlyWhenThereIsAGesture()
    {
        Assert.Equal("Delete", ResultHeaderText.WithShortcut("Delete", ""));
        Assert.Equal("Delete (Del)", ResultHeaderText.WithShortcut("Delete", "Del"));
    }
}
