using DbSchemaManager.Application.Compare;
using DbSchemaManager.Desktop.ViewModels;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Desktop.Tests;

/// <summary>比對第二步差異樹的展開、收合與選取。</summary>
public class DiffTreeTests
{
    private static readonly string[] Collapsed = ["▸ Table", "▸ View"];
    private static readonly string[] Objects = ["▾ Table", "  A", "  ▸ B", "  ▸ C", "▾ View", "  V"];

    private readonly DiffViewModel _diff = Create();

    /// <summary>新增 table A 與 view V；table B 多一個欄位與 index、C 多一個欄位。</summary>
    private static DiffViewModel Create()
    {
        var id = new Column("Id", new ColumnType("int", GenericType.Int), false);
        var name = id with { Name = "Name" };
        var baseSchema = new DatabaseSchema(DatabaseKind.SqlServer,
            [
                new("dbo.A", [id]),
                new("dbo.B", [id, name], Indexes: [new TableIndex("IX_B", ["Id"], false)]),
                new("dbo.C", [id, name]),
            ],
            [new("dbo.V", "CREATE VIEW dbo.V AS SELECT 1 AS X")]);
        var target = new DatabaseSchema(DatabaseKind.SqlServer, [new("dbo.B", [id]), new("dbo.C", [id])]);
        return new DiffViewModel(new CompareResult(SchemaComparer.Compare(baseSchema, target), false,
            DatabaseKind.SqlServer, DatabaseKind.SqlServer, baseSchema, target), "基準", "目標");
    }

    private IEnumerable<string> Tree => _diff.Rows.Select(row => row switch
    {
        FolderRow f => Line(f, f.Caret, f.Title),
        ObjectRow o => Line(o, o.Caret, o.Name),
        ItemRow i => Line(i, "", i.Name),
        _ => throw new InvalidOperationException(),
    });

    private static string Line(DiffRow row, string caret, string name) =>
        new string(' ', (int)(row.Indent.Left - 6) / 9) + (caret.Length > 0 ? $"{caret} " : "") + name;

    private FolderRow Folder(string title) => _diff.Rows.OfType<FolderRow>().Single(r => r.Title == title);

    private ObjectRow Object(string name) => _diff.Rows.OfType<ObjectRow>().Single(r => r.Name == name);

    private ItemRow Item(string name) => _diff.Rows.OfType<ItemRow>().Single(r => r.Name == name);

    [Fact]
    public void Starts_collapsed() => Assert.Equal(Collapsed, Tree);

    [Fact]
    public void Object_type_expands_and_collapses()
    {
        Folder("Table").ToggleCommand.Execute(null);
        Assert.Equal(["▾ Table", "  A", "  ▸ B", "  ▸ C", "▸ View"], Tree);

        Folder("Table").ToggleCommand.Execute(null);
        Assert.Equal(Collapsed, Tree);
    }

    [Fact]
    public void Object_expands_with_open_categories_and_collapses()
    {
        _diff.ExpandAllCommand.Execute(null);
        Object("B").ToggleCommand.Execute(null);
        Assert.Equal(["▾ Table", "  A", "  ▾ B", "    ▾ Columns", "      Name", "    ▾ Indexes", "      IX_B", "  ▸ C", "▾ View", "  V"], Tree);

        Object("B").ToggleCommand.Execute(null);
        Assert.Equal(Objects, Tree);
    }

    [Fact]
    public void Category_collapses_and_stays_collapsed()
    {
        _diff.ExpandAllCommand.Execute(null);
        Object("B").ToggleCommand.Execute(null);
        Folder("Columns").ToggleCommand.Execute(null);
        string[] expected = ["▾ Table", "  A", "  ▾ B", "    ▸ Columns", "    ▾ Indexes", "      IX_B", "  ▸ C", "▾ View", "  V"];
        Assert.Equal(expected, Tree);

        Object("B").ToggleCommand.Execute(null);
        Object("B").ToggleCommand.Execute(null);
        Assert.Equal(expected, Tree);

        Folder("Columns").ToggleCommand.Execute(null);
        Assert.Contains("      Name", Tree);
    }

    [Fact]
    public void Expand_all_lists_objects_only()
    {
        _diff.ExpandAllCommand.Execute(null);
        Assert.Equal(Objects, Tree);

        Object("B").ToggleCommand.Execute(null);
        _diff.ExpandAllCommand.Execute(null);
        Assert.Equal(Objects, Tree);
    }

    [Fact]
    public void Collapse_all_lists_object_types_only()
    {
        _diff.ExpandAllCommand.Execute(null);
        Object("B").ToggleCommand.Execute(null);

        _diff.CollapseAllCommand.Execute(null);
        Assert.Equal(Collapsed, Tree);

        Folder("Table").ToggleCommand.Execute(null);
        Assert.Equal(["▾ Table", "  A", "  ▸ B", "  ▸ C", "▸ View"], Tree);
    }

    [Fact]
    public void Only_the_last_selected_row_is_marked()
    {
        _diff.ExpandAllCommand.Execute(null);
        Object("B").ToggleCommand.Execute(null);
        Assert.DoesNotContain(_diff.Rows, r => r.IsSelected);

        Object("A").SelectCommand.Execute(null);
        Assert.Equal([Object("A")], _diff.Rows.Where(r => r.IsSelected));

        Item("IX_B").SelectCommand.Execute(null);
        Assert.Equal([Item("IX_B")], _diff.Rows.Where(r => r.IsSelected));
    }

    [Fact]
    public void Selected_row_and_expansion_are_kept_when_filtering()
    {
        _diff.ExpandAllCommand.Execute(null);
        Object("B").ToggleCommand.Execute(null);
        var before = Tree.ToList();
        Item("IX_B").SelectCommand.Execute(null);
        var detail = _diff.Detail;

        _diff.SelectedObject = _diff.ObjectFilters.Single(f => f.Label == "View");
        Assert.Equal(["▾ View", "  V"], Tree);
        Assert.DoesNotContain(_diff.Rows, r => r.IsSelected);
        Assert.Same(detail, _diff.Detail);

        _diff.SelectedObject = _diff.ObjectFilters[0];
        Assert.Equal(before, Tree);
        Assert.Equal([Item("IX_B")], _diff.Rows.Where(r => r.IsSelected));

        _diff.Search = "IX_B";
        Assert.Equal(["▾ Table", "  ▾ B", "    ▾ Indexes", "      IX_B"], Tree);
        Assert.Equal([Item("IX_B")], _diff.Rows.Where(r => r.IsSelected));
    }
}
