using DbSchemaManager.Application.Browse;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Tests;

public class BaselineYamlServiceTests
{
    private sealed class Reader(Func<string, DatabaseSchema> read) : ISchemaReader
    {
        public DatabaseKind Kind => DatabaseKind.SqlServer;

        public Task<DatabaseSchema> ReadAsync(ConnectionSettings connection, string password, CancellationToken cancellationToken) =>
            Task.FromResult(read(password));
    }

    private sealed class Folders : ISchemaFolderStore
    {
        public Dictionary<string, DatabaseSchema> Schemas { get; } = [];

        public void Write(string folder, DatabaseSchema schema) => Schemas[folder] = schema;

        public DatabaseSchema? Read(string folder) => Schemas.GetValueOrDefault(folder);

        public IReadOnlyDictionary<string, string> RelativePaths(SchemaObjectKind kind, IEnumerable<string> names) => names.ToDictionary(n => n, n => $"{kind}/{n}.yaml");
    }

    private static readonly DatabaseSchema Db = new(DatabaseKind.SqlServer,
        Tables: [new Table("dbo.Customer", [new Column("Id", new ColumnType("int", GenericType.Int), false)])]);

    private static readonly ConnectionSettings SqlServer = new() { Name = "ERP", Kind = DatabaseKind.SqlServer };

    private readonly Folders _folders = new();
    private readonly PasswordCache _passwords = new();

    private BaselineYamlService Service(Func<string, DatabaseSchema>? read = null) =>
        new(new SchemaSourceLoader([new Reader(read ?? (_ => Db))], _folders, _passwords), _folders);

    [Fact]
    public async Task Writes_the_database_schema_to_the_empty_folder_and_remembers_the_password()
    {
        var service = Service();

        var schema = await service.CreateAsync("yaml", SqlServer, "pw");

        Assert.Same(Db, schema);
        Assert.Same(Db, _folders.Schemas["yaml"]);
        Assert.True(service.HasPassword(SqlServer));
    }

    [Fact]
    public async Task Refuses_a_folder_that_already_has_a_schema()
    {
        var existing = new DatabaseSchema(DatabaseKind.SqlServer);
        _folders.Schemas["yaml"] = existing;

        await Assert.ThrowsAsync<InvalidOperationException>(() => Service().CreateAsync("yaml", SqlServer, "pw"));
        Assert.Same(existing, _folders.Schemas["yaml"]);
    }

    [Fact]
    public async Task Unsupported_database_writes_nothing()
    {
        var postgres = SqlServer with { Kind = DatabaseKind.PostgreSql };

        var ex = await Assert.ThrowsAsync<NotSupportedException>(() => Service().CreateAsync("yaml", postgres, "pw"));

        Assert.Equal("尚未支援讀取這種資料庫的 schema", ex.Message);
        Assert.Empty(_folders.Schemas);
    }

    [Fact]
    public async Task Connection_failure_writes_nothing_and_forgets_the_password()
    {
        var service = Service(_ => throw new InvalidOperationException("Login failed"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateAsync("yaml", SqlServer, "bad"));

        Assert.Empty(_folders.Schemas);
        Assert.True(service.NeedsPassword(SqlServer));
    }
}
