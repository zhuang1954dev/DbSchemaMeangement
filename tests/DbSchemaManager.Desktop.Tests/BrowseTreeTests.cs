using DbSchemaManager.Desktop.ViewModels;

namespace DbSchemaManager.Desktop.Tests;

/// <summary>專案 Schema 頁的樹的展開、收合與選取。</summary>
public class BrowseTreeTests : IAsyncLifetime
{
    private static readonly string[] Collapsed = ["▸ Table", "▸ View"];
    private static readonly string[] Objects = ["▾ Table", "  ▸ A", "  ▸ B", "▾ View", "  V"];

    private BrowseViewModel _browse = null!;

    public async Task InitializeAsync() => _browse = await BrowsePage.LoadAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private IEnumerable<string> Tree => _browse.Rows.Select(row => row switch
    {
        BrowseFolderRow f => Line(f, f.Caret, f.Title),
        BrowseObjectRow o => Line(o, o.Caret, o.Name),
        BrowseItemRow i => Line(i, "", i.Name),
        _ => throw new InvalidOperationException(),
    });

    private static string Line(DiffRow row, string caret, string name) =>
        new string(' ', (int)(row.Indent.Left - 6) / 9) + (caret.Length > 0 ? $"{caret} " : "") + name;

    private BrowseFolderRow Folder(string title) => _browse.Rows.OfType<BrowseFolderRow>().Single(r => r.Title == title);

    private BrowseObjectRow Object(string name) => _browse.Rows.OfType<BrowseObjectRow>().Single(r => r.Name == name);

    private BrowseItemRow Item(string name) => _browse.Rows.OfType<BrowseItemRow>().Single(r => r.Name == name);

    [Fact]
    public void Starts_collapsed() => Assert.Equal(Collapsed, Tree);

    [Fact]
    public void Object_type_expands_and_collapses()
    {
        Folder("Table").ToggleCommand.Execute(null);
        Assert.Equal(["▾ Table", "  ▸ A", "  ▸ B", "▸ View"], Tree);

        Folder("Table").ToggleCommand.Execute(null);
        Assert.Equal(Collapsed, Tree);
    }

    [Fact]
    public void Object_expands_with_open_categories_and_collapses()
    {
        _browse.ExpandAllCommand.Execute(null);
        Object("A").ToggleCommand.Execute(null);
        Assert.Equal(["▾ Table", "  ▾ A", "    ▾ Columns", "      Id", "    ▾ Indexes", "      IX_A", "  ▸ B", "▾ View", "  V"], Tree);

        Object("A").ToggleCommand.Execute(null);
        Assert.Equal(Objects, Tree);
    }

    [Fact]
    public void Program_object_does_not_expand()
    {
        _browse.ExpandAllCommand.Execute(null);

        Object("V").ToggleCommand.Execute(null);

        Assert.Equal(Objects, Tree);
    }

    [Fact]
    public void Category_collapses_and_stays_collapsed()
    {
        _browse.ExpandAllCommand.Execute(null);
        Object("A").ToggleCommand.Execute(null);
        Folder("Columns").ToggleCommand.Execute(null);
        string[] expected = ["▾ Table", "  ▾ A", "    ▸ Columns", "    ▾ Indexes", "      IX_A", "  ▸ B", "▾ View", "  V"];
        Assert.Equal(expected, Tree);

        Object("A").ToggleCommand.Execute(null);
        Object("A").ToggleCommand.Execute(null);
        Assert.Equal(expected, Tree);

        Folder("Columns").ToggleCommand.Execute(null);
        Assert.Contains("      Id", Tree);
    }

    [Fact]
    public void Expand_all_lists_objects_only()
    {
        _browse.ExpandAllCommand.Execute(null);
        Assert.Equal(Objects, Tree);

        Object("A").ToggleCommand.Execute(null);
        _browse.ExpandAllCommand.Execute(null);
        Assert.Equal(Objects, Tree);
    }

    [Fact]
    public void Collapse_all_lists_object_types_only()
    {
        _browse.ExpandAllCommand.Execute(null);
        Object("A").ToggleCommand.Execute(null);

        _browse.CollapseAllCommand.Execute(null);
        Assert.Equal(Collapsed, Tree);

        Folder("Table").ToggleCommand.Execute(null);
        Assert.Equal(["▾ Table", "  ▸ A", "  ▸ B", "▸ View"], Tree);
    }

    [Fact]
    public void Only_the_last_selected_row_is_marked()
    {
        _browse.ExpandAllCommand.Execute(null);
        Object("A").ToggleCommand.Execute(null);
        Assert.DoesNotContain(_browse.Rows, r => r.IsSelected);

        Object("B").SelectCommand.Execute(null);
        Assert.Equal([Object("B")], _browse.Rows.Where(r => r.IsSelected));

        Item("IX_A").SelectCommand.Execute(null);
        Assert.Equal([Item("IX_A")], _browse.Rows.Where(r => r.IsSelected));
    }

    [Fact]
    public void Selected_row_and_expansion_are_kept_when_filtering()
    {
        _browse.ExpandAllCommand.Execute(null);
        Object("A").ToggleCommand.Execute(null);
        var before = Tree.ToList();
        Item("IX_A").SelectCommand.Execute(null);
        var detail = _browse.Detail;

        _browse.SelectedObject = _browse.ObjectFilters.Single(f => f.Label == "View");
        Assert.Equal(["▾ View", "  V"], Tree);
        Assert.DoesNotContain(_browse.Rows, r => r.IsSelected);
        Assert.Same(detail, _browse.Detail);

        _browse.SelectedObject = _browse.ObjectFilters[0];
        Assert.Equal(before, Tree);
        Assert.Equal([Item("IX_A")], _browse.Rows.Where(r => r.IsSelected));

        _browse.Search = "IX_A";
        Assert.DoesNotContain("  ▸ B", Tree);
        Assert.Equal([Item("IX_A")], _browse.Rows.Where(r => r.IsSelected));
    }
}
