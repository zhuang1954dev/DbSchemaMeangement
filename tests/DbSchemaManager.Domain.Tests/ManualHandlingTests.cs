using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Domain.Tests;

public class ManualHandlingTests
{
    private static readonly ColumnType Int = new("int", GenericType.Int);
    private static readonly ColumnType BigInt = new("bigint", GenericType.BigInt);
    private static readonly Identity OneOne = new(1, 1);

    private static Column Col(
        string name = "Id", ColumnType? type = null, string? description = null, Identity? identity = null, ComputedColumn? computed = null) =>
        new(name, type ?? Int, false, description, identity, computed);

    private static Table T(params Column[] columns) => new("dbo.T", columns);

    private static DatabaseSchema Schema(DatabaseKind kind, params Table[] tables) => new(kind, Tables: tables);

    /// <summary>比對並檢查目標是 YAML 時：不標示需手動處理，全部套用後與基準相同。</summary>
    private static List<SchemaDifference> Compare(Table? b, Table? t, DatabaseKind kind = DatabaseKind.SqlServer)
    {
        var bs = Schema(kind, b is null ? [] : [b]);
        var ts = Schema(kind, t is null ? [] : [t]);
        var yaml = SchemaComparer.Compare(bs, ts);
        Assert.All(yaml, d => Assert.Null(d.ManualReason));
        Assert.Empty(SchemaComparer.Compare(bs, SchemaApplier.Apply(bs, ts, Items(yaml))));

        var result = Items(SchemaComparer.Compare(bs, ts, kind));
        Assert.Empty(SchemaComparer.Compare(bs, SchemaApplier.Apply(bs, ts, result)));
        Assert.Equal(result, SchemaComparer.ForOutput(Items(yaml), bs, ts, kind));
        return result;
    }

    private static List<SchemaDifference> Items(IEnumerable<SchemaDifference> all) =>
        all.Where(d => d is not { ChildKind: null, Kind: DifferenceKind.Modified }).ToList();

    public static TheoryData<Identity?, Identity?> IdentityDifferences => new()
    {
        { OneOne, null }, { null, OneOne }, { OneOne, new Identity(1000, 1) }, { OneOne, new Identity(1, 10) },
    };

    [Theory]
    [MemberData(nameof(IdentityDifferences))]
    public void Identity_difference_is_manual(Identity? b, Identity? t)
    {
        var d = Assert.Single(Compare(T(Col(identity: b)), T(Col(identity: t))));

        Assert.Equal("IDENTITY 不同，要在 SSMS 重建 table", d.ManualReason);
        Assert.Equal((null, DifferenceRestriction.None), (d.Part, d.Restriction));
    }

    [Fact]
    public void Oracle_identity_start_is_not_compared()
    {
        var b = T(Col(identity: new Identity(171, 1)));

        Assert.Empty(Compare(b, T(Col(identity: OneOne)), DatabaseKind.Oracle));
        Assert.Null(Assert.Single(Compare(b, T(Col(identity: OneOne, description: "舊")), DatabaseKind.Oracle)).ManualReason);
        Identity[] others = [new(1, 10), new(1, 1, IdentityGeneration.ByDefault)];
        Assert.All(others, t =>
            Assert.Equal("IDENTITY 不同，請檢查 SQL 後自行執行", Assert.Single(Compare(b, T(Col(identity: t)), DatabaseKind.Oracle)).ManualReason));
        // 跨資料庫種類仍比對起始值
        Assert.Single(Items(SchemaComparer.Compare(Schema(DatabaseKind.SqlServer, b), Schema(DatabaseKind.Oracle, T(Col(identity: OneOne))))));
    }

    [Fact]
    public void Identity_and_description_are_split()
    {
        var items = Compare(T(Col(identity: OneOne, description: "客戶編號")), T(Col(description: "編號")));

        Assert.Equal([ColumnPart.Description, ColumnPart.Identity], items.Select(i => i.Part));
        Assert.Equal([false, true], items.Select(i => i.ManualReason is not null));
    }

    [Fact]
    public void Applying_one_part_leaves_the_other_part_unchanged()
    {
        var b = Schema(DatabaseKind.SqlServer, T(Col(type: BigInt, identity: OneOne, description: "客戶編號")));
        var t = Schema(DatabaseKind.SqlServer, T(Col(description: "編號")));
        var items = Items(SchemaComparer.Compare(b, t, DatabaseKind.SqlServer));

        Assert.Equal(Col(type: BigInt, description: "客戶編號"), SchemaApplier.Apply(b, t, [items[0]]).Tables[0].Columns[0]);
        Assert.Equal(Col(identity: OneOne, description: "編號"), SchemaApplier.Apply(b, t, [items[1]]).Tables[0].Columns[0]);
    }

    [Fact]
    public void Identity_and_type_are_split_only_when_the_column_is_not_used()
    {
        var b = T(Col(type: BigInt, identity: OneOne));
        var t = T(Col());
        Assert.Equal([ColumnPart.Type, ColumnPart.Identity], Compare(b, t).Select(i => i.Part));

        Table[] used =
        [
            t with { PrimaryKey = new PrimaryKey("PK", ["Id"]) },
            t with { Indexes = [new TableIndex("IX", ["Id"], false)] },
            t with { ForeignKeys = [new ForeignKey("FK", ["Id"], "dbo.P", ["Id"])] },
            t with { Constraints = [new TableConstraint("DF", ConstraintKind.Default, ["Id"], "((0))")] },
            t with { Constraints = [new TableConstraint("CK", ConstraintKind.Check, [], "([Id]>(0))")] },
        ];
        Assert.All(used, x =>
        {
            var d = Assert.Single(Compare(
                b with { PrimaryKey = x.PrimaryKey, Indexes = x.Indexes, ForeignKeys = x.ForeignKeys, Constraints = x.Constraints }, x));
            Assert.Null(d.Part);
            Assert.NotNull(d.ManualReason);
        });
    }

    [Fact]
    public void Removing_identity_from_a_column_that_becomes_nullable_is_not_split() =>
        Assert.Null(Assert.Single(Compare(T(Col() with { IsNullable = true }), T(Col(identity: OneOne)))).Part);

    [Fact]
    public void Check_constraint_on_a_longer_column_name_does_not_count_as_used()
    {
        var check = new TableConstraint("CK", ConstraintKind.Check, [], "([CustomerId]>(0))");

        var items = Compare(
            T(Col(type: BigInt, identity: OneOne)) with { Constraints = [check] }, T(Col()) with { Constraints = [check] });

        Assert.Equal(2, items.Count);
    }

    [Fact]
    public void Computed_expression_or_swap_is_manual()
    {
        var computed = T(Col(computed: new ComputedColumn("([Qty]*(2))")));

        Assert.Equal("運算式不同，要刪除並重建欄位",
            Assert.Single(Compare(computed, T(Col(computed: new ComputedColumn("([Qty])"))))).ManualReason);
        Assert.Equal("一般欄位改成 computed column，要刪除並重建欄位，原本的資料會消失",
            Assert.Single(Compare(computed, T(Col()))).ManualReason);
        Assert.Equal("computed column 改成一般欄位，要刪除並重建欄位，新欄位沒有資料",
            Assert.Single(Compare(T(Col()), computed)).ManualReason);
        // 重建欄位時描述會一起消失，所以不拆成兩項
        Assert.NotNull(Assert.Single(Compare(T(Col(computed: new ComputedColumn("([Qty])"), description: "新")), computed)).ManualReason);
    }

    [Fact]
    public void Computed_persisted_or_description_is_done_by_the_tool()
    {
        var b = T(Col(computed: new ComputedColumn("([Qty])", IsPersisted: true), description: "金額"));

        Assert.Null(Assert.Single(Compare(b, T(Col(computed: new ComputedColumn("([Qty])"))))).ManualReason);
    }

    [Fact]
    public void Oracle_virtual_expression_and_description_are_split()
    {
        var items = Compare(
            T(Col(computed: new ComputedColumn("\"QTY\"*2"), description: "金額")),
            T(Col(computed: new ComputedColumn("\"QTY\""))), DatabaseKind.Oracle);

        Assert.Equal([ColumnPart.Description, ColumnPart.Expression], items.Select(i => i.Part));
    }

    private static readonly TableIndex Plain = new("IX", ["Id"], false);
    private static readonly ForeignKey Key = new("FK", ["Id"], "dbo.P", ["Id"]);

    [Fact]
    public void Modified_index_using_desc_or_clustered_on_either_side_is_manual()
    {
        TableIndex[] special = [Plain with { DescendingColumns = ["Id"] }, Plain with { IsClustered = true }];
        Assert.All(special, x =>
        {
            var with = T(Col()) with { Indexes = [x] };
            var without = T(Col()) with { Indexes = [Plain] };
            Assert.NotNull(Assert.Single(Compare(with, without)).ManualReason);
            Assert.NotNull(Assert.Single(Compare(without, with)).ManualReason);
            // 刪除只需要 DROP INDEX
            Assert.Null(Assert.Single(Compare(T(Col()), with)).ManualReason);
        });
    }

    [Fact]
    public void Index_include_is_manual_only_when_just_the_order_differs()
    {
        static Table With(TableIndex i) => T(Col()) with { Indexes = [i] };
        var two = Plain with { IncludedColumns = ["OrderDate", "Amount"] };
        var swapped = Plain with { IncludedColumns = ["Amount", "OrderDate"] };

        Assert.Empty(Compare(With(two), With(two with { IncludedColumns = ["OrderDate", "Amount"] })));
        Assert.Equal("INCLUDE 順序不同，要刪除並重建 index", Assert.Single(Compare(With(two), With(swapped))).ManualReason);
        // 欄位不同，或另外還有其他差異時由工具執行
        Assert.Null(Assert.Single(Compare(With(two), With(Plain with { IncludedColumns = ["OrderDate"] }))).ManualReason);
        Assert.Null(Assert.Single(Compare(With(two), With(Plain))).ManualReason);
        Assert.Null(Assert.Single(Compare(With(two), With(swapped with { IsUnique = true }))).ManualReason);
        Assert.Null(Assert.Single(Compare(With(two), T(Col()))).ManualReason);
        // 使用 DESC 或 CLUSTERED 時需手動處理
        Assert.NotNull(Assert.Single(Compare(
            With(two with { DescendingColumns = ["Id"] }), With(Plain with { DescendingColumns = ["Id"] }))).ManualReason);
        Assert.NotNull(Assert.Single(Compare(With(two), With(Plain with { IsClustered = true }))).ManualReason);
    }

    [Fact]
    public void Column_used_by_include_counts_as_used_by_the_index()
    {
        var index = new TableIndex("IX", ["Other"], false, IncludedColumns: ["Id"]);
        var wide = Col(identity: OneOne) with { DataType = new ColumnType("bigint", GenericType.BigInt) };

        // IDENTITY 與型別都不同，而且欄位被 index 使用：不拆成兩項
        Assert.Null(Assert.Single(Compare(T(wide), T(Col()) with { Indexes = [index] }).Where(d => d.ChildKind == SchemaChildKind.Column)).Part);
        Assert.Equal(2, Compare(T(wide), T(Col())).Count(d => d.ChildKind == SchemaChildKind.Column));
    }

    [Fact]
    public void Yaml_target_applies_an_include_order_difference_directly()
    {
        var b = new DatabaseSchema(DatabaseKind.SqlServer, [T(Col()) with { Indexes = [Plain with { IncludedColumns = ["A", "B"] }] }]);
        var t = new DatabaseSchema(DatabaseKind.SqlServer, [T(Col()) with { Indexes = [Plain with { IncludedColumns = ["B", "A"] }] }]);
        var differences = SchemaComparer.Compare(b, t);

        Assert.Null(differences.Single(d => d.ChildKind == SchemaChildKind.Index).ManualReason);
        Assert.Empty(SchemaComparer.Compare(b, SchemaApplier.Apply(b, t, differences)));
    }

    [Fact]
    public void Modified_nonclustered_primary_key_and_on_update_are_manual()
    {
        var pk = new PrimaryKey("PK", ["Id"]);
        Assert.NotNull(Assert.Single(Compare(
            T(Col()) with { PrimaryKey = pk with { IsNonClustered = true } }, T(Col()) with { PrimaryKey = pk })).ManualReason);
        Assert.NotNull(Assert.Single(Compare(
            T(Col()) with { ForeignKeys = [Key] },
            T(Col()) with { ForeignKeys = [Key with { OnUpdate = ReferentialAction.Cascade }] })).ManualReason);
    }

    [Fact]
    public void Filter_or_on_delete_difference_is_done_by_the_tool()
    {
        var d = Compare(
            T(Col()) with { Indexes = [Plain with { Filter = "([Id]>(1))" }], ForeignKeys = [Key with { OnDelete = ReferentialAction.Cascade }] },
            T(Col()) with { Indexes = [Plain], ForeignKeys = [Key] });

        Assert.Equal(2, d.Count);
        Assert.All(d, x => Assert.Null(x.ManualReason));
    }

    [Theory]
    [InlineData(DatabaseKind.SqlServer)]
    [InlineData(DatabaseKind.Oracle)]
    public void Added_items_are_done_by_the_tool(DatabaseKind kind)
    {
        var existing = T(Col());
        Table[] added =
        [
            T(Col(), Col("X", identity: OneOne)),
            T(Col(), Col("X", computed: new ComputedColumn("([Id])"))),
            existing with { PrimaryKey = new PrimaryKey("PK", ["Id"], IsNonClustered: true) },
            existing with { Indexes = [Plain with { DescendingColumns = ["Id"] }] },
            existing with { Indexes = [Plain with { IsClustered = true }] },
            existing with { ForeignKeys = [Key with { OnUpdate = ReferentialAction.SetNull }] },
        ];

        Assert.All(added, x =>
        {
            Assert.Null(Assert.Single(Compare(x, existing, kind)).ManualReason);
            Assert.Null(Assert.Single(Compare(x, null, kind)).ManualReason);
        });
    }

    [Fact]
    public void Cross_database_added_table_with_settings_is_manual()
    {
        Assert.NotNull(Cross(T(Col(identity: OneOne))).ManualReason);
        Assert.NotNull(Cross(T(Col()) with { Indexes = [Plain with { Filter = "([Id]>(1))" }] }).ManualReason);
        Assert.NotNull(Cross(T(Col()) with { Indexes = [Plain with { DescendingColumns = ["Id"] }] }).ManualReason);
        Assert.NotNull(Cross(T(Col()) with { PrimaryKey = new PrimaryKey("PK", ["Id"], IsNonClustered: true) }).ManualReason);
        Assert.NotNull(Cross(T(Col()) with { ForeignKeys = [Key with { OnUpdate = ReferentialAction.Cascade }] }).ManualReason);
        Assert.Null(Cross(T(Col())).ManualReason);

        static SchemaDifference Cross(Table b) => Assert.Single(SchemaComparer.Compare(
            Schema(DatabaseKind.SqlServer, b), Schema(DatabaseKind.Oracle), DatabaseKind.Oracle));
    }
}
