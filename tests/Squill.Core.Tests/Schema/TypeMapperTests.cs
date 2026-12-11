using Squill.Core.Schema.CrossEngine;
using Xunit;

namespace Squill.Core.Tests.Schema;

public sealed class TypeMapperTests
{
    private static readonly SqliteTypeMapper Sqlite = new();
    private static readonly PostgresTypeMapper Postgres = new();
    private static readonly MySqlTypeMapper MySql = new();

    private static NeutralType Whole(int bits, bool auto = false) => new(NeutralFamily.WholeNumber, Precision: bits, IsAutoIncrement: auto);

    public static TheoryData<string, NeutralType, LossKind?> SqliteCases() => new()
    {
        { "INTEGER", Whole(64), null },
        { "int", Whole(64), null },
        { "BIGINT", Whole(64), null },
        { "SMALLINT", Whole(64), null },
        { "UNSIGNED BIG INT", Whole(64), null },
        { "VARCHAR(40)", new(NeutralFamily.Text, Length: 40), null },
        { "varchar", new(NeutralFamily.Text), LossKind.LengthUnknown },
        { "NVARCHAR(100)", new(NeutralFamily.Text, Length: 100), null },
        { "VARYING CHARACTER(10)", new(NeutralFamily.Text, Length: 10), null },
        { "TEXT", new(NeutralFamily.Text), null },
        { "CLOB", new(NeutralFamily.Text), null },
        { "BOOLEAN", new(NeutralFamily.Boolean), null },
        { "DATETIME", new(NeutralFamily.DateTime), null },
        { "DATE", new(NeutralFamily.Date), null },
        { "JSON", new(NeutralFamily.Json), null },
        { "BLOB", new(NeutralFamily.Binary), null },
        { "REAL", new(NeutralFamily.FloatingPoint, Precision: 53), null },
        { "DOUBLE PRECISION", new(NeutralFamily.FloatingPoint, Precision: 53), null },
        { "NUMERIC(10,2)", new(NeutralFamily.DecimalNumber, Precision: 10, Scale: 2), null },
        { "DECIMAL(8)", new(NeutralFamily.DecimalNumber, Precision: 8, Scale: 0), null },
        { "NUMERIC", new(NeutralFamily.DecimalNumber), LossKind.PrecisionUnknown },
        { "MYINTTYPE", Whole(64), LossKind.AffinityGuess },
        { "NCLOBBY", new(NeutralFamily.Text), LossKind.AffinityGuess },
        { "FLOATY", new(NeutralFamily.FloatingPoint, Precision: 53), LossKind.AffinityGuess },
        { "", new(NeutralFamily.Text), LossKind.AffinityGuess },
        { "FOO(((", new(NeutralFamily.Text), LossKind.AffinityGuess },
    };

    [Theory]
    [MemberData(nameof(SqliteCases))]
    public void Sqlite_ToNeutral(string text, NeutralType expected, LossKind? loss)
    {
        var (type, l) = Sqlite.ToNeutral(text);
        Assert.Equal(expected, type);
        Assert.Equal(loss, l?.Kind);
    }

    [Fact]
    public void Sqlite_IntegerPrimaryKeyIsA64BitIdentityOnlyForPlainInteger()
    {
        Assert.Equal(Whole(64, true), Sqlite.ToNeutral("INTEGER", true).Type);
        Assert.Equal(Whole(64), Sqlite.ToNeutral("BIGINT", true).Type);
        Assert.Equal(Whole(64), Sqlite.ToNeutral("INTEGER", false).Type);
    }

    public static TheoryData<string, NeutralType, LossKind?> PostgresCases() => new()
    {
        { "smallint", Whole(16), null },
        { "integer", Whole(32), null },
        { "bigint", Whole(64), null },
        { "serial", Whole(32, true), null },
        { "bigserial", Whole(64, true), null },
        { "numeric(18,2)", new(NeutralFamily.DecimalNumber, Precision: 18, Scale: 2), null },
        { "numeric", new(NeutralFamily.DecimalNumber), LossKind.PrecisionUnknown },
        { "real", new(NeutralFamily.FloatingPoint, Precision: 24), null },
        { "double precision", new(NeutralFamily.FloatingPoint, Precision: 53), null },
        { "boolean", new(NeutralFamily.Boolean), null },
        { "text", new(NeutralFamily.Text), null },
        { "varchar(255)", new(NeutralFamily.Text, Length: 255), null },
        { "character varying(20)", new(NeutralFamily.Text, Length: 20), null },
        { "char(1)", new(NeutralFamily.Text, Length: 1), null },
        { "date", new(NeutralFamily.Date), null },
        { "time", new(NeutralFamily.Time), null },
        { "timestamp", new(NeutralFamily.DateTime), null },
        { "timestamptz", new(NeutralFamily.DateTimeOffset), null },
        { "uuid", new(NeutralFamily.Uuid), null },
        { "jsonb", new(NeutralFamily.Json), null },
        { "bytea", new(NeutralFamily.Binary), null },
        { "tsvector", new(NeutralFamily.Unknown), LossKind.NoEquivalent },
    };

    [Theory]
    [MemberData(nameof(PostgresCases))]
    public void Postgres_ToNeutral(string text, NeutralType expected, LossKind? loss)
    {
        var (type, l) = Postgres.ToNeutral(text);
        Assert.Equal(expected, type);
        Assert.Equal(loss, l?.Kind);
    }

    [Theory]
    [InlineData("INTEGER", "bigint")]
    [InlineData("VARCHAR(40)", "varchar(40)")]
    [InlineData("TEXT", "text")]
    [InlineData("BOOLEAN", "boolean")]
    [InlineData("DATETIME", "timestamp")]
    [InlineData("JSON", "jsonb")]
    [InlineData("BLOB", "bytea")]
    [InlineData("REAL", "double precision")]
    [InlineData("NUMERIC(10,2)", "numeric(10,2)")]
    [InlineData("UUID", "uuid")]
    public void SqliteToPostgres_RoundTripsTheDeclaredType(string sqlite, string postgres)
    {
        var (neutral, _) = Sqlite.ToNeutral(sqlite);
        Assert.Equal(postgres, Postgres.FromNeutral(neutral).TypeText);
    }

    [Fact]
    public void FromNeutral_FlagsWhatHasNoExactTarget()
    {
        Assert.Equal(LossKind.NoEquivalent, Postgres.FromNeutral(new NeutralType(NeutralFamily.Unknown)).Loss?.Kind);
        Assert.Equal(LossKind.PrecisionUnknown, Postgres.FromNeutral(new NeutralType(NeutralFamily.DecimalNumber)).Loss?.Kind);
        Assert.Null(Postgres.FromNeutral(new NeutralType(NeutralFamily.Text)).Loss);
        Assert.Equal(("smallint", null), Postgres.FromNeutral(Whole(16)));
        Assert.Equal(("integer", null), Postgres.FromNeutral(Whole(32)));
        Assert.Equal(("real", null), Postgres.FromNeutral(new NeutralType(NeutralFamily.FloatingPoint, Precision: 24)));
        Assert.Equal(("timestamptz", null), Postgres.FromNeutral(new NeutralType(NeutralFamily.DateTimeOffset)));
        Assert.Equal("DATETIME", Sqlite.FromNeutral(new NeutralType(NeutralFamily.DateTimeOffset)).TypeText);
    }

    public static TheoryData<string, NeutralType, LossKind?> MySqlCases() => new()
    {
        { "tinyint", Whole(16), null },
        { "tinyint(1)", new(NeutralFamily.Boolean), null },
        { "smallint", Whole(16), null },
        { "mediumint", Whole(32), null },
        { "int", Whole(32), null },
        { "bigint", Whole(64), null },
        { "tinyint unsigned", Whole(16), null },
        { "smallint unsigned", Whole(32), null },
        { "mediumint unsigned", Whole(32), null },
        { "int unsigned", Whole(64), null },
        { "int(10) unsigned zerofill", Whole(64), null },
        { "bigint unsigned", new(NeutralFamily.DecimalNumber, Precision: 20, Scale: 0), LossKind.UnsignedWidened },
        { "decimal(10,2) unsigned", new(NeutralFamily.DecimalNumber, Precision: 10, Scale: 2), LossKind.UnsignedWidened },
        { "decimal(18,4)", new(NeutralFamily.DecimalNumber, Precision: 18, Scale: 4), null },
        { "bit(1)", new(NeutralFamily.Boolean), null },
        { "bit(8)", new(NeutralFamily.Binary), null },
        { "float", new(NeutralFamily.FloatingPoint, Precision: 24), null },
        { "double", new(NeutralFamily.FloatingPoint, Precision: 53), null },
        { "char(3)", new(NeutralFamily.Text, Length: 3), null },
        { "varchar(50)", new(NeutralFamily.Text, Length: 50), null },
        { "text", new(NeutralFamily.Text), null },
        { "longtext", new(NeutralFamily.Text), null },
        { "enum('sad','ok','happy')", new(NeutralFamily.Text), LossKind.EnumAsText },
        { "set('a','b')", new(NeutralFamily.Text), LossKind.EnumAsText },
        { "varbinary(16)", new(NeutralFamily.Binary), null },
        { "blob", new(NeutralFamily.Binary), null },
        { "date", new(NeutralFamily.Date), null },
        { "time", new(NeutralFamily.Time), LossKind.TimeRange },
        { "datetime(3)", new(NeutralFamily.DateTime), null },
        { "timestamp", new(NeutralFamily.DateTime), null },
        { "year", Whole(16), null },
        { "json", new(NeutralFamily.Json), null },
        { "geometry", new(NeutralFamily.Unknown), LossKind.NoEquivalent },
    };

    [Theory]
    [MemberData(nameof(MySqlCases))]
    public void MySql_ToNeutral(string text, NeutralType expected, LossKind? loss)
    {
        var (type, l) = MySql.ToNeutral(text);
        Assert.Equal(expected, type);
        Assert.Equal(loss, l?.Kind);
    }

    [Theory]
    [InlineData("int unsigned", "bigint")]
    [InlineData("tinyint(1)", "boolean")]
    [InlineData("datetime(3)", "timestamp")]
    [InlineData("varchar(50)", "varchar(50)")]
    [InlineData("json", "jsonb")]
    [InlineData("blob", "bytea")]
    [InlineData("double", "double precision")]
    public void MySqlToPostgres_MapsTheDeclaredType(string mysql, string postgres) =>
        Assert.Equal(postgres, Postgres.FromNeutral(MySql.ToNeutral(mysql).Type).TypeText);

    [Fact]
    public void MySql_FromNeutral()
    {
        Assert.Equal(("tinyint(1)", null), MySql.FromNeutral(new NeutralType(NeutralFamily.Boolean)));
        Assert.Equal(("int", null), MySql.FromNeutral(Whole(32)));
        Assert.Equal(("json", null), MySql.FromNeutral(new NeutralType(NeutralFamily.Json)));
        Assert.Equal(LossKind.NoEquivalent, MySql.FromNeutral(new NeutralType(NeutralFamily.Uuid)).Loss?.Kind);
        Assert.Equal("char(36)", MySql.FromNeutral(new NeutralType(NeutralFamily.Uuid)).TypeText);
        Assert.Equal(LossKind.NoEquivalent, MySql.FromNeutral(new NeutralType(NeutralFamily.DateTimeOffset)).Loss?.Kind);
    }

    [Fact]
    public void LossCodes_AreTheCrossEngineMessageCodes()
    {
        Assert.Equal("crossengine.loss.affinityGuess", new Loss(LossKind.AffinityGuess, "x").Code);
        Assert.Equal("crossengine.loss.noEquivalent", new Loss(LossKind.NoEquivalent, "x").Code);
        Assert.Equal("crossengine.loss.lengthUnknown", new Loss(LossKind.LengthUnknown, "x").Code);
        Assert.Equal("crossengine.loss.precisionUnknown", new Loss(LossKind.PrecisionUnknown, "x").Code);
        Assert.Equal("crossengine.loss.unsignedWidened", new Loss(LossKind.UnsignedWidened, "x").Code);
        Assert.Equal("crossengine.loss.enumAsText", new Loss(LossKind.EnumAsText, "x").Code);
        Assert.Equal("crossengine.loss.timeRange", new Loss(LossKind.TimeRange, "x").Code);
    }

    [Fact]
    public void Names_KeepTheSqliteNameAndUseTheTargetSchema()
    {
        Assert.Equal(("public", "Order Items"), new CrossEngineNames().Table("Order Items"));
        Assert.Equal(("app", "t"), new CrossEngineNames("app").Table("t"));
    }
}
