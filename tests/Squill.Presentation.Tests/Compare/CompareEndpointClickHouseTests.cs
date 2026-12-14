using Squill.Core;
using Squill.Presentation.Compare;
using Squill.Presentation.Sessions;
using Squill.Presentation.Localization;
using Xunit;

namespace Squill.Presentation.Tests.Compare;

public sealed class CompareEndpointClickHouseTests
{
    [Fact]
    public void List_LeavesAClickHouseSessionOut()
    {
        var schema = new SchemaSnapshot(null, []);
        var profile = new ConnectionProfile(Guid.NewGuid(), "ch", DatabaseDialect.ClickHouse, "h", 8123, "default", "u", null, null);
        var session = new ConnectionSession(profile, null!, schema, null);

        Assert.Empty(CompareEndpoint.List([session]));
    }

    [Fact]
    public void ReadOnlyEngine_AnswersOnlyForClickHouse()
    {
        foreach (var d in Enum.GetValues<DatabaseDialect>())
            Assert.Equal(d == DatabaseDialect.ClickHouse, ReadOnlyEngine.Reason(d) is not null);
    }
}
