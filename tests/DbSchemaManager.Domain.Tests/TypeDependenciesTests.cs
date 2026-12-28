using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Domain.Tests;

public class TypeDependenciesTests
{
    private static readonly ObjectRef Code = new(SchemaObjectKind.Type, "dbo.Code");
    private static readonly ObjectRef CodeList = new(SchemaObjectKind.Type, "dbo.CodeList");
    private static readonly ObjectRef Proc = new(SchemaObjectKind.Procedure, "dbo.P4");
    private static readonly ObjectRef Check = new(SchemaObjectKind.Function, "dbo.FCheck");
    private static readonly ObjectRef Constraint = new(SchemaObjectKind.Table, "dbo.T", SchemaChildKind.Constraint, "CK_T");
    private static readonly ObjectRef View = new(SchemaObjectKind.View, "dbo.V");
    private static readonly ObjectRef Column = new(SchemaObjectKind.Table, "dbo.T", SchemaChildKind.Column, "C");

    [Fact]
    public void Users_are_dropped_before_what_they_use()
    {
        var d = new TypeDependencies([new(Code, CodeList), new(CodeList, Proc), new(Code, Check), new(Check, Constraint)]);

        Assert.Equal([Proc, CodeList, Constraint, Check, Code], d.DropOrder([Code]));
        Assert.Equal([Proc, CodeList], d.DropOrder([CodeList]));
        Assert.Empty(d.BlockersOf(Code));
    }

    [Fact]
    public void Non_blocking_use_only_affects_the_order()
    {
        var alone = new TypeDependencies([new(Code, Check), new(Check, View, Blocks: false)]);
        Assert.Equal([Check, Code], alone.DropOrder([Code]));

        var both = new TypeDependencies([new(Code, Check), new(Code, View), new(Check, View, Blocks: false)]);
        Assert.Equal([View, Check, Code], both.DropOrder([Code]));
    }

    [Fact]
    public void Objects_using_each_other_are_listed_once()
    {
        var d = new TypeDependencies([new(Code, Check), new(Code, View), new(Check, View, false), new(View, Check, false)]);

        Assert.Equal(3, d.DropOrder([Code]).Count);
    }

    [Fact]
    public void Columns_and_objects_that_cannot_be_rebuilt_are_blockers()
    {
        var d = new TypeDependencies([new(Code, Column), new(Code, Proc), new(Code, Check)], NotRebuildable: [Proc]);

        Assert.Equal(["dbo.P4", "dbo.T.C"], d.BlockersOf(Code).Select(o => o.DisplayName).Order(StringComparer.Ordinal));
    }
}
