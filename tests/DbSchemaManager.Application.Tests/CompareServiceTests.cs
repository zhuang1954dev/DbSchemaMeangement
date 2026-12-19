using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Tests;

public class CompareServiceTests
{
    private sealed class FakeReader(DatabaseKind kind, Func<ConnectionSettings, string, DatabaseSchema> read) : ISchemaReader
    {
        public int Calls { get; private set; }
        public DatabaseKind Kind => kind;

        public Task<DatabaseSchema> ReadAsync(ConnectionSettings connection, string password, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(read(connection, password));
        }
    }

    private sealed class FakeFolders(Dictionary<string, DatabaseSchema> schemas) : ISchemaFolderStore
    {
        public void Write(string folder, DatabaseSchema schema) => schemas[folder] = schema;
        public DatabaseSchema? Read(string folder) => schemas.GetValueOrDefault(folder);
    }

    private sealed class FakeExports(Dictionary<string, (DatabaseSchema Schema, string? Password)> files) : ISchemaExportStore
    {
        public void Write(string path, DatabaseSchema schema, string? password) => files[path] = (schema, password);
        public bool IsEncrypted(string path) => files[path].Password is not null;

        public DatabaseSchema Read(string path, string? password)
        {
            var (schema, expected) = files[path];
            if (expected is null)
            {
                return schema;
            }

            if (string.IsNullOrEmpty(password))
            {
                throw new PasswordRequiredException();
            }

            return password == expected ? schema : throw new WrongPasswordException();
        }
    }

    private static DatabaseSchema WithTable(DatabaseKind kind, params string[] columns) => new(
        kind,
        Tables: [new Table("dbo.T", columns.Select(c => new Column(c, new ColumnType("int", GenericType.Int), false)).ToList())]);

    private readonly Dictionary<string, DatabaseSchema> _folders = [];
    private readonly Dictionary<string, (DatabaseSchema, string?)> _exports = [];
    private readonly PasswordCache _passwords = new();
    private readonly ConnectionSettings _connection = new() { Name = "ERP", Kind = DatabaseKind.SqlServer };

    private (SchemaSourceLoader Loader, FakeReader Reader) Create(Func<ConnectionSettings, string, DatabaseSchema>? read = null)
    {
        var reader = new FakeReader(DatabaseKind.SqlServer, read ?? ((_, _) => WithTable(DatabaseKind.SqlServer, "A", "B")));
        var folders = new FakeFolders(_folders);
        return (new SchemaSourceLoader([reader], folders, new FakeExports(_exports), _passwords), reader);
    }

    [Fact]
    public async Task Compares_database_against_yaml_folder_and_lists_differences()
    {
        _folders["/yaml"] = WithTable(DatabaseKind.SqlServer, "A");
        var (loader, _) = Create();

        var result = await new CompareService(loader).CompareAsync(
            new DatabaseSource(_connection), new FolderSource("/yaml"), "pw", null);

        Assert.False(result.TargetIsEmpty);
        Assert.Equal([DifferenceKind.Modified, DifferenceKind.Added], result.Differences.Select(d => d.Kind));
        Assert.Equal("B", result.Differences[1].ChildName);
    }

    [Fact]
    public async Task Same_source_on_both_sides_is_rejected()
    {
        var (loader, _) = Create();

        await Assert.ThrowsAsync<ArgumentException>(() => new CompareService(loader).CompareAsync(
            new FolderSource("/yaml"), new FolderSource("/yaml"), null, null));
    }

    [Fact]
    public async Task Empty_target_folder_is_flagged_and_every_object_is_added()
    {
        var (loader, _) = Create();

        var result = await new CompareService(loader).CompareAsync(
            new DatabaseSource(_connection), new FolderSource("/does/not/exist"), "pw", null);

        Assert.True(result.TargetIsEmpty);
        var table = Assert.Single(result.Differences);
        Assert.Equal((SchemaObjectKind.Table, DifferenceKind.Added), (table.ObjectKind, table.Kind));
    }

    [Fact]
    public async Task Folder_with_schema_but_no_objects_is_an_empty_target()
    {
        _folders["/yaml"] = new DatabaseSchema(DatabaseKind.SqlServer);
        var (loader, _) = Create();

        var result = await new CompareService(loader).CompareAsync(
            new DatabaseSource(_connection), new FolderSource("/yaml"), "pw", null);

        Assert.True(result.TargetIsEmpty);
    }

    [Fact]
    public async Task Empty_folder_as_base_is_not_flagged_and_everything_is_removed()
    {
        _folders["/yaml"] = WithTable(DatabaseKind.SqlServer, "A");

        var (loader, _) = Create();
        var result = await new CompareService(loader).CompareAsync(
            new FolderSource("/none"), new FolderSource("/yaml"), null, null);

        Assert.False(result.TargetIsEmpty);
        Assert.Equal(DifferenceKind.Removed, Assert.Single(result.Differences).Kind);
    }

    [Fact]
    public async Task Both_sides_without_schema_is_an_error()
    {
        var (loader, _) = Create();

        await Assert.ThrowsAsync<InvalidOperationException>(() => new CompareService(loader).CompareAsync(
            new FolderSource("/a"), new FolderSource("/b"), null, null));
    }

    [Fact]
    public async Task Database_password_is_required_then_remembered_after_success()
    {
        var (loader, reader) = Create();
        var source = new DatabaseSource(_connection);

        Assert.True(loader.NeedsPassword(source));
        await Assert.ThrowsAsync<PasswordRequiredException>(() => loader.LoadAsync(source, null));

        await loader.LoadAsync(source, "pw");

        Assert.False(loader.NeedsPassword(source));
        Assert.True(loader.HasPassword(source));
        await loader.LoadAsync(source, null);
        Assert.Equal(2, reader.Calls);
    }

    [Fact]
    public async Task Failed_database_read_forgets_the_password()
    {
        var (loader, _) = Create((_, _) => throw new InvalidOperationException("login failed"));
        var source = new DatabaseSource(_connection);
        _passwords.Set(_connection.Id, "old");

        await Assert.ThrowsAsync<InvalidOperationException>(() => loader.LoadAsync(source, "bad"));

        Assert.True(loader.NeedsPassword(source));
    }

    [Fact]
    public async Task Database_without_a_reader_is_not_supported()
    {
        var (loader, _) = Create();
        var postgres = new DatabaseSource(new ConnectionSettings { Kind = DatabaseKind.PostgreSql });

        Assert.False(loader.CanRead(DatabaseKind.PostgreSql));
        await Assert.ThrowsAsync<NotSupportedException>(() => loader.LoadAsync(postgres, "pw"));
    }

    [Fact]
    public async Task Forgetting_a_password_asks_for_it_again()
    {
        var (loader, _) = Create();
        var source = new DatabaseSource(_connection);
        await loader.LoadAsync(source, "pw");

        loader.ForgetPassword(source);

        Assert.True(loader.NeedsPassword(source));
    }

    [Fact]
    public async Task Encrypted_export_needs_password_and_wrong_password_gives_no_result()
    {
        _exports["/a.yaml"] = (WithTable(DatabaseKind.SqlServer, "A"), "right");
        var (loader, _) = Create();
        var source = new ExportFileSource("/a.yaml");

        Assert.True(loader.NeedsPassword(source));
        await Assert.ThrowsAsync<PasswordRequiredException>(() => loader.LoadAsync(source, null));
        await Assert.ThrowsAsync<WrongPasswordException>(() => loader.LoadAsync(source, "wrong"));
        Assert.True(loader.NeedsPassword(source));

        Assert.NotNull(await loader.LoadAsync(source, "right"));
        Assert.False(loader.NeedsPassword(source));
        Assert.NotNull(await loader.LoadAsync(source, null));
    }

    [Fact]
    public async Task Unencrypted_export_never_asks_for_a_password()
    {
        _exports["/a.yaml"] = (WithTable(DatabaseKind.SqlServer, "A"), null);
        var (loader, _) = Create();

        Assert.False(loader.NeedsPassword(new ExportFileSource("/a.yaml")));
        Assert.NotNull(await loader.LoadAsync(new ExportFileSource("/a.yaml"), null));
    }

    [Fact]
    public async Task Any_two_source_types_can_be_compared()
    {
        _folders["/yaml"] = WithTable(DatabaseKind.SqlServer, "A");
        _exports["/a.yaml"] = (WithTable(DatabaseKind.SqlServer, "A", "B"), null);
        var (loader, _) = Create();
        var service = new CompareService(loader);

        var result = await service.CompareAsync(new ExportFileSource("/a.yaml"), new FolderSource("/yaml"), null, null);
        var reverse = await service.CompareAsync(new FolderSource("/yaml"), new ExportFileSource("/a.yaml"), null, null);

        Assert.Equal(DifferenceKind.Added, result.Differences[1].Kind);
        Assert.Equal(DifferenceKind.Removed, reverse.Differences[1].Kind);
    }

    [Fact]
    public async Task Different_kinds_compare_when_both_sides_are_yaml()
    {
        _folders["/yaml"] = WithTable(DatabaseKind.SqlServer, "A");
        _exports["/a.yaml"] = (WithTable(DatabaseKind.Oracle, "A"), null);
        var (loader, _) = Create();

        var result = await new CompareService(loader).CompareAsync(
            new FolderSource("/yaml"), new ExportFileSource("/a.yaml"), null, null);

        Assert.Equal((DatabaseKind.SqlServer, DatabaseKind.Oracle), (result.BaseKind, result.TargetKind));
    }

    [Fact]
    public async Task Different_kinds_with_a_database_side_is_rejected_without_connecting()
    {
        _folders["/yaml"] = WithTable(DatabaseKind.Oracle, "A");
        var (loader, reader) = Create();
        var service = new CompareService(loader);

        await Assert.ThrowsAsync<CrossDatabaseCompareException>(() => service.CompareAsync(
            new DatabaseSource(_connection), new FolderSource("/yaml"), "pw", null));
        await Assert.ThrowsAsync<CrossDatabaseCompareException>(() => service.CompareAsync(
            new FolderSource("/yaml"), new DatabaseSource(_connection), null, "pw"));
        await Assert.ThrowsAsync<CrossDatabaseCompareException>(() => service.CompareAsync(
            new DatabaseSource(_connection), new DatabaseSource(new ConnectionSettings { Kind = DatabaseKind.Oracle }), "pw", "pw"));
        Assert.Equal(0, reader.Calls);
    }

    [Fact]
    public async Task Same_kind_database_and_yaml_can_be_compared()
    {
        _folders["/yaml"] = WithTable(DatabaseKind.SqlServer, "A");
        var (loader, reader) = Create();

        await new CompareService(loader).CompareAsync(new DatabaseSource(_connection), new FolderSource("/yaml"), "pw", null);

        Assert.Equal(1, reader.Calls);
    }
}
