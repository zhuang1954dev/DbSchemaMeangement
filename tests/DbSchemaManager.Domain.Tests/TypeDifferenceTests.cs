using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Domain.Tests;

public class TypeDifferenceTests
{
    private const DatabaseKind Sql = DatabaseKind.SqlServer;
    private static readonly ObjectRef Phone = new(SchemaObjectKind.Type, "dbo.Phone");
    private static readonly ObjectRef Function = new(SchemaObjectKind.Function, "dbo.F1");

    private static UserType Alias(string name, int length = 20) => new(name, $"CREATE TYPE {name} FROM varchar({length}) NULL");

    private static UserType TableType(string name, string column = "Id") => new(name, $"CREATE TYPE {name} AS TABLE (\n    [{column}] int NULL\n)");

    private static SchemaDifference ModifiedPhone(params ObjectUse[] uses)
    {
        var target = new DatabaseSchema(Sql, Types: [Alias("dbo.Phone")]) { TypeDependencies = new(uses) };
        return Assert.Single(SchemaComparer.Compare(new DatabaseSchema(Sql, Types: [Alias("dbo.Phone", 30)]), target, Sql));
    }

    [Fact]
    public void Type_used_by_a_column_is_manual()
    {
        var d = ModifiedPhone(new ObjectUse(Phone, new(SchemaObjectKind.Table, "dbo.T", SchemaChildKind.Column, "Mobile")));
        Assert.Equal("dbo.T.Mobile 使用這個 Type，要先處理後才能刪除並重建 Type", d.ManualReason);
    }

    [Fact]
    public void Type_used_by_a_computed_column_through_a_function_is_manual() =>
        Assert.Contains("dbo.T.L", ModifiedPhone(
            new(Phone, Function), new(Function, new(SchemaObjectKind.Table, "dbo.T", SchemaChildKind.Column, "L"))).ManualReason);

    [Fact]
    public void Type_used_only_by_objects_that_can_be_rebuilt_is_not_manual() =>
        Assert.Null(ModifiedPhone(
            new(Phone, new(SchemaObjectKind.Procedure, "dbo.P1")),
            new(Phone, new(SchemaObjectKind.Type, "dbo.PhoneList")),
            new(Phone, Function),
            new(Function, new(SchemaObjectKind.Table, "dbo.T", SchemaChildKind.Constraint, "CK_T"))).ManualReason);

    [Fact]
    public void Oracle_type_used_by_a_table_or_another_type_is_manual()
    {
        var used = new ObjectRef(SchemaObjectKind.Type, "T_IN");
        var list = new ObjectRef(SchemaObjectKind.Type, "T_LIST");
        var column = new ObjectRef(SchemaObjectKind.Table, "TB", SchemaChildKind.Column, "C");
        var b = new DatabaseSchema(DatabaseKind.Oracle, Types: [new("T_FREE", "new"), new("T_IN", "new")]);
        var t = new DatabaseSchema(DatabaseKind.Oracle, Types: [new("T_FREE", "old"), new("T_IN", "old")])
        {
            TypeDependencies = new([new(used, list), new(list, column)], NotRebuildable: [list, column]),
        };

        var reasons = SchemaComparer.Compare(b, t, DatabaseKind.Oracle).ToDictionary(d => d.ObjectName, d => d.ManualReason);

        Assert.Null(reasons["T_FREE"]);
        Assert.Equal("TB.C、T_LIST 使用這個 Type，要先處理後才能刪除並重建 Type", reasons["T_IN"]);
    }

    [Fact]
    public void Yaml_target_is_not_manual()
    {
        var b = new DatabaseSchema(Sql, Types: [Alias("dbo.Phone", 30)]);
        var t = new DatabaseSchema(Sql, Types: [Alias("dbo.Phone")]);

        Assert.Null(Assert.Single(SchemaComparer.Compare(b, t)).ManualReason);
        Assert.Null(Assert.Single(SchemaComparer.Compare(b, t, Sql)).ManualReason);
        Assert.Empty(SchemaComparer.Compare(b, SchemaApplier.Apply(b, t, SchemaComparer.Compare(b, t))));
    }

    [Fact]
    public void Types_come_before_tables_and_alias_types_are_created_first_and_dropped_last()
    {
        var b = new DatabaseSchema(Sql, Tables: [new Table("dbo.A", [])], Procedures: [new("dbo.A", "x")],
            Types: [TableType("dbo.AddedList"), TableType("dbo.ChangedList", "New"), Alias("dbo.ZAdded")]);
        var t = new DatabaseSchema(Sql,
            Types: [Alias("dbo.AOld"), TableType("dbo.ChangedList"), TableType("dbo.OldList")]);

        Assert.Equal(
            ["dbo.ZAdded", "dbo.AddedList", "dbo.ChangedList", "dbo.OldList", "dbo.AOld", "dbo.A", "dbo.A"],
            SchemaComparer.Compare(b, t, Sql).Select(d => d.ObjectName));
    }
}
