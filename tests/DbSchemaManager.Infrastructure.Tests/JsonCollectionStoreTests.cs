using DbSchemaManager.Application.Collections;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;
using DbSchemaManager.Infrastructure.Files;

namespace DbSchemaManager.Infrastructure.Tests;

public sealed class JsonCollectionStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }
    }

    private static SavedCollection Sample(string name, DateTimeOffset savedAt) => new()
    {
        Name = name,
        Base = new SavedSource
        {
            Type = SourceType.TempConnection,
            Connection = new ConnectionSettings { Name = "臨時連線", Kind = DatabaseKind.SqlServer, Host = "db", Database = "ERP" },
            DisplayName = "臨時連線 db/ERP",
        },
        Target = new SavedSource { Type = SourceType.OtherFolder, Path = "/schema", DisplayName = "YAML /schema" },
        Items = ["Table|dbo.Customer|Column||Email|Added"],
        Hidden = ["View|dbo.v|Definition|||Modified"],
        SavedAt = savedAt,
    };

    [Fact]
    public void List_without_folder_is_empty()
    {
        Assert.Empty(new JsonCollectionStore(_dir).List(Guid.NewGuid()));
    }

    [Fact]
    public void Save_then_list_round_trips_and_orders_newest_first()
    {
        var store = new JsonCollectionStore(_dir);
        var project = Guid.NewGuid();
        var older = Sample("舊", DateTimeOffset.Parse("2026-12-01T10:00:00+08:00"));
        var newer = Sample("新", DateTimeOffset.Parse("2026-12-02T10:00:00+08:00"));

        store.Save(project, older);
        store.Save(project, newer);
        var list = store.List(project);

        Assert.Equal(["新", "舊"], list.Select(c => c.Name));
        var read = list[1];
        Assert.Equal(older.Id, read.Id);
        Assert.Equal(SourceType.TempConnection, read.Base.Type);
        Assert.Equal("db", read.Base.Connection!.Host);
        Assert.Equal("/schema", read.Target.Path);
        Assert.Equal(older.Items, read.Items);
        Assert.Equal(older.Hidden, read.Hidden);
        Assert.Equal(older.SavedAt, read.SavedAt);
    }

    [Fact]
    public void Save_with_same_id_overwrites()
    {
        var store = new JsonCollectionStore(_dir);
        var c = Sample("A", DateTimeOffset.Now);

        store.Save(null, c);
        store.Save(null, c with { Name = "B" });

        Assert.Equal(["B"], store.List(null).Select(x => x.Name));
    }

    [Fact]
    public void Lists_are_separated_by_project()
    {
        var store = new JsonCollectionStore(_dir);
        store.Save(Guid.NewGuid(), Sample("A", DateTimeOffset.Now));

        Assert.Empty(store.List(Guid.NewGuid()));
        Assert.Empty(store.List(null));
    }

    [Fact]
    public void Delete_removes_the_file()
    {
        var store = new JsonCollectionStore(_dir);
        var project = Guid.NewGuid();
        var c = Sample("A", DateTimeOffset.Now);
        store.Save(project, c);

        store.Delete(project, c.Id);

        Assert.Empty(store.List(project));
    }
}
