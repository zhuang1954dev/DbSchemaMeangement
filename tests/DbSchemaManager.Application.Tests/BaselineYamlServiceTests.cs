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

        public string RelativePath(SchemaObjectKind kind, string name) => $"{kind}/{name}.yaml";
    }

    private static readonly DatabaseSchema Db = new(DatabaseKind.SqlServer,
        Tables: [new Table("dbo.Customer", [new Column("Id", new ColumnType("int", GenericType.Int), false)])]);

    private static readonly ConnectionSettings SqlServer = new() { Name = "ERP", Kind = DatabaseKind.SqlServer };

    private readonly Folders _folders = new();
    private readonly PasswordCache _passwords = new();

    private BaselineYamlService Service(Func<string, DatabaseSchema>? read = null) =>
        new(new SchemaSourceLoader([new Reader(read ?? (_ => Db))], _folders, _passwords), _folders);

    private static readonly Func<DatabaseSchema, IReadOnlyList<CaseConflict>, Task<IReadOnlyList<SchemaObjectKey>?>> NoConflict =
        (_, _) => throw new InvalidOperationException("不應該要求選擇");

    private static readonly DatabaseSchema CaseDb = new(DatabaseKind.SqlServer,
        Tables: [new Table("dbo.Orders", []), new Table("dbo.ORDERS", []), new Table("dbo.Customer", [])]);

    [Fact]
    public async Task Names_differing_only_in_case_are_saved_after_choosing_one()
    {
        IReadOnlyList<CaseConflict>? asked = null;

        await Service(_ => CaseDb).CreateAsync("yaml", SqlServer, "pw", (_, conflicts) =>
        {
            asked = conflicts;
            return Task.FromResult<IReadOnlyList<SchemaObjectKey>?>([new(SchemaObjectKind.Table, "dbo.ORDERS")]);
        });

        Assert.Equal(["dbo.ORDERS", "dbo.Orders"], Assert.Single(asked!).Names);
        Assert.Equal(["dbo.ORDERS", "dbo.Customer"], _folders.Schemas["yaml"].Tables.Select(t => t.Name));
    }

    [Fact]
    public async Task Cancelling_the_choice_writes_nothing()
    {
        var schema = await Service(_ => CaseDb).CreateAsync("yaml", SqlServer, "pw",
            (_, _) => Task.FromResult<IReadOnlyList<SchemaObjectKey>?>(null));

        Assert.Null(schema);
        Assert.Empty(_folders.Schemas);
    }

    [Fact]
    public async Task Writes_the_database_schema_to_the_empty_folder_and_remembers_the_password()
    {
        var service = Service();

        var schema = await service.CreateAsync("yaml", SqlServer, "pw", NoConflict);

        Assert.Same(Db, schema);
        Assert.Same(Db, _folders.Schemas["yaml"]);
        Assert.True(_passwords.TryGet(SqlServer.Id, out _));
    }

    [Fact]
    public async Task Refuses_a_folder_that_already_has_a_schema()
    {
        var existing = new DatabaseSchema(DatabaseKind.SqlServer);
        _folders.Schemas["yaml"] = existing;

        await Assert.ThrowsAsync<InvalidOperationException>(() => Service().CreateAsync("yaml", SqlServer, "pw", NoConflict));
        Assert.Same(existing, _folders.Schemas["yaml"]);
    }

    [Fact]
    public async Task Unsupported_database_writes_nothing()
    {
        var postgres = SqlServer with { Kind = DatabaseKind.PostgreSql };

        var ex = await Assert.ThrowsAsync<NotSupportedException>(() => Service().CreateAsync("yaml", postgres, "pw", NoConflict));

        Assert.Equal("尚未支援讀取這種資料庫的 schema", ex.Message);
        Assert.Empty(_folders.Schemas);
    }

    [Fact]
    public async Task Connection_failure_writes_nothing_and_forgets_the_password()
    {
        var service = Service(_ => throw new InvalidOperationException("Login failed"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateAsync("yaml", SqlServer, "bad", NoConflict));

        Assert.Empty(_folders.Schemas);
        Assert.False(_passwords.TryGet(SqlServer.Id, out _));
    }
}
