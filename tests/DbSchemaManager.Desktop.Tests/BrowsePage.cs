using DbSchemaManager.Application.Settings;
using DbSchemaManager.Desktop.ViewModels;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Desktop.Tests;

/// <summary>專案 Schema 頁：table A（一個欄位、一個 index）、table B（一個欄位）與 view V。</summary>
internal static class BrowsePage
{
    private const string Folder = "/project";

    public static async Task<BrowseViewModel> LoadAsync()
    {
        var id = new Column("Id", new ColumnType("int", GenericType.Int), false);
        var folders = new FakeFolders();
        folders.Schemas[Folder] = new DatabaseSchema(DatabaseKind.SqlServer,
            [new("dbo.A", [id], Indexes: [new TableIndex("IX_A", ["Id"], false)]), new("dbo.B", [id])],
            [new("dbo.V", "CREATE VIEW dbo.V AS SELECT 1 AS X")]);
        var page = new BrowseViewModel(new ProjectSettings { Name = "P", YamlFolder = Folder }, folders);
        for (var i = 0; page.HasMessage && i < 500; i++)
        {
            await Task.Delay(10);
        }

        Assert.Equal("", page.Message);
        return page;
    }
}
