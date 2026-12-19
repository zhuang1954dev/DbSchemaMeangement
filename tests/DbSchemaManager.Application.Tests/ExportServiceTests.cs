using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Tests;

public class ExportServiceTests
{
    private sealed class FakeReader(DatabaseSchema schema) : ISchemaReader
    {
        public string? Password { get; private set; }
        public DatabaseKind Kind => DatabaseKind.SqlServer;

        public Task<DatabaseSchema> ReadAsync(ConnectionSettings connection, string password, CancellationToken cancellationToken)
        {
            Password = password;
            return Task.FromResult(schema);
        }
    }

    private sealed class FakeFolders(Dictionary<string, DatabaseSchema> schemas) : ISchemaFolderStore
    {
        public void Write(string folder, DatabaseSchema schema) => schemas[folder] = schema;
        public DatabaseSchema? Read(string folder) => schemas.GetValueOrDefault(folder);
    }

    private sealed class FakeExports : ISchemaExportStore
    {
        public Dictionary<string, (DatabaseSchema Schema, string? Password)> Files { get; } = [];
        public void Write(string path, DatabaseSchema schema, string? password) => Files[path] = (schema, password);
        public bool IsEncrypted(string path) => Files[path].Password is not null;
        public DatabaseSchema Read(string path, string? password) => Files[path].Schema;
    }

    private static readonly DatabaseSchema Schema = new(
        DatabaseKind.SqlServer,
        Tables: [new Table("dbo.T", [new Column("A", new ColumnType("int", GenericType.Int), false)])]);

    private readonly Dictionary<string, DatabaseSchema> _folders = [];
    private readonly FakeExports _exports = new();
    private readonly FakeReader _reader = new(Schema);

    private ExportService Create() =>
        new(new SchemaSourceLoader([_reader], new FakeFolders(_folders), _exports, new PasswordCache()), _exports);

    [Fact]
    public async Task Exports_folder_schema_without_encryption()
    {
        _folders["/yaml"] = Schema;

        await Create().ExportAsync(new FolderSource("/yaml"), null, "/out.yaml", null);

        Assert.Same(Schema, _exports.Files["/out.yaml"].Schema);
        Assert.Null(_exports.Files["/out.yaml"].Password);
    }

    [Fact]
    public async Task Exports_database_schema_with_encryption_password()
    {
        var source = new DatabaseSource(new ConnectionSettings { Name = "ERP", Kind = DatabaseKind.SqlServer });

        await Create().ExportAsync(source, "db-secret", "/out.yaml", "file-secret");

        Assert.Equal("db-secret", _reader.Password);
        Assert.Equal("file-secret", _exports.Files["/out.yaml"].Password);
    }

    [Fact]
    public async Task Folder_without_schema_cannot_be_exported()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Create().ExportAsync(new FolderSource("/empty"), null, "/out.yaml", null));

        Assert.Equal("來源沒有 schema 可以匯出", ex.Message);
        Assert.Empty(_exports.Files);
    }

    [Theory]
    [InlineData(false, "", "", null)]
    [InlineData(true, "", "", "請輸入密碼")]
    [InlineData(true, "abc", "abd", "兩次輸入的密碼不一致")]
    [InlineData(true, "abc", "abc", null)]
    public void Validates_encryption_password(bool encrypt, string password, string confirm, string? expected)
    {
        Assert.Equal(expected, ExportService.ValidatePassword(encrypt, password, confirm));
    }
}
