namespace RoadRegistry.Projector.Tests.Infrastructure;

using FluentAssertions;
using RoadRegistry.Projector.Infrastructure;
using Column = RoadRegistry.Projector.Infrastructure.PostgreSqlShadowReadModelPromoter.Column;
using Table = RoadRegistry.Projector.Infrastructure.PostgreSqlShadowReadModelPromoter.Table;

public class PostgreSqlShadowReadModelPromoterTests
{
    private const string History = "__EFMigrationsHistory";

    private static Table NewTable(string name, params Column[] columns)
    {
        var table = new Table(name);
        table.Columns.AddRange(columns);
        return table;
    }

    private static Column Id => new("id", "integer", IsGenerated: false, IsIdentity: false);
    private static Column Name => new("name", "text", IsGenerated: false, IsIdentity: false);

    [Fact]
    public void TheSameTablesWithTheSameColumnsCanBeCopied()
    {
        // Whatever the order of the columns, and the migrations history is only in the live schema.
        Table[] live = [NewTable("a", Id, Name), NewTable(History, Id)];
        Table[] shadow = [NewTable("a", Name, Id)];

        PostgreSqlShadowReadModelPromoter.FindDifference(live, shadow, History).Should().BeNull();
    }

    [Fact]
    public void ATableThatIsOnlyInOneOfTheTwoSchemasIsRefused()
    {
        Table[] one = [NewTable("a", Id)];
        Table[] two = [NewTable("a", Id), NewTable("b", Id)];

        PostgreSqlShadowReadModelPromoter.FindDifference(one, two, History).Should().StartWith("table b is in the shadow schema and not in the live one");
        PostgreSqlShadowReadModelPromoter.FindDifference(two, one, History).Should().StartWith("table b is in the live schema and not in the shadow one");
    }

    [Theory]
    [InlineData("name", "text", false)]
    [InlineData("id", "bigint", false)]
    [InlineData("id", "integer", true)]
    public void ATableWithOtherColumnsIsRefused(string name, string type, bool isGenerated)
    {
        Table[] live = [NewTable("a", Id)];
        Table[] shadow = [NewTable("a", new Column(name, type, isGenerated, IsIdentity: false))];

        PostgreSqlShadowReadModelPromoter.FindDifference(live, shadow, History).Should().StartWith("table a does not have the same columns");
    }

    [Fact]
    public void ATableIsCopiedAfterTheTablesItRefersTo()
    {
        Table[] tables = [NewTable("a_lane", Id), NewTable("b_segment", Id), NewTable("c_node", Id)];

        var ordered = PostgreSqlShadowReadModelPromoter.OrderForCopy(tables, [("a_lane", "b_segment"), ("b_segment", "b_segment")]);

        ordered.Select(x => x.Name).Should().Equal("b_segment", "a_lane", "c_node");
    }

    [Fact]
    public void TheCopyLeavesOutWhatIsGeneratedAndKeepsTheIdentity()
    {
        var table = NewTable("a", new Column("id", "integer", IsGenerated: false, IsIdentity: true), Name, new Column("upper", "text", IsGenerated: true, IsIdentity: false));

        table.CopyScript("shadow", "live").Should().Be(
            "INSERT INTO \"live\".\"a\" (\"id\", \"name\") OVERRIDING SYSTEM VALUE SELECT \"id\", \"name\" FROM \"shadow\".\"a\";");
    }
}
