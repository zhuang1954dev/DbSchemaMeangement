using System.Text;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Schema;
using DbSchemaManager.Infrastructure.Files.Schemas;

namespace DbSchemaManager.Infrastructure.Tests;

public sealed class SchemaExportStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dbschema-export-" + Guid.NewGuid().ToString("N"));
    private readonly SchemaExportStore _store = new();

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string PathOf(string name) => Path.Combine(_root, name);

    private static DatabaseSchema Sample() => new(
        DatabaseKind.Oracle,
        Tables:
        [
            new Table(
                "CUSTOMER",
                [
                    new Column("ID", new ColumnType("NUMBER", GenericType.Int, Precision: 9, Scale: 0), false),
                    new Column("NAME", new ColumnType("NVARCHAR2", GenericType.String, Length: 80, Unicode: true), true),
                ],
                new PrimaryKey("PK_CUSTOMER", ["ID"]),
                [new TableIndex("IX_NAME", ["NAME"], false)],
                [new ForeignKey("FK_REGION", ["ID"], "REGION", ["ID"])],
                [
                    new TableConstraint("CK_ID", ConstraintKind.Check, [], "ID > 0"),
                    new TableConstraint("NAME", ConstraintKind.Default, ["NAME"], "'x'"),
                    new TableConstraint("UQ_NAME", ConstraintKind.Unique, ["NAME"]),
                ]),
        ],
        Views: [new View("V_CUSTOMER", "CREATE OR REPLACE VIEW V_CUSTOMER AS\nSELECT * FROM CUSTOMER")],
        Procedures: [new StoredProcedure("P_GET", "CREATE OR REPLACE PROCEDURE P_GET AS\nBEGIN\n  NULL;\nEND;")],
        Types: [new UserType("T_PHONE", "CREATE OR REPLACE TYPE T_PHONE AS OBJECT (n VARCHAR2(20))")]);

    private static Dictionary<string, string> Snapshot(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(folder, f), File.ReadAllText);

    [Theory]
    [InlineData(null)]
    [InlineData("secret password")]
    public void Export_then_read_gives_same_schema(string? password)
    {
        var file = PathOf("schema.yaml");
        _store.Write(file, Sample(), password);

        var read = _store.Read(file, password);

        // 兩份 schema 寫成 YAML 資料夾後的檔案完全相同，代表內容一致
        var folders = new YamlSchemaFolderStore();
        folders.Write(PathOf("a"), Sample());
        folders.Write(PathOf("b"), read);
        Assert.Equal(Snapshot(PathOf("a")).OrderBy(p => p.Key), Snapshot(PathOf("b")).OrderBy(p => p.Key));
        Assert.Equal(DatabaseKind.Oracle, read.Kind);
    }

    [Fact]
    public void Unencrypted_export_is_one_yaml_file_with_all_object_types()
    {
        var file = PathOf("schema.yaml");
        _store.Write(file, Sample(), null);

        var text = File.ReadAllText(file);

        Assert.False(_store.IsEncrypted(file));
        foreach (var key in new[] { "dbKind:", "tables:", "views:", "procedures:", "types:" })
        {
            Assert.Contains(key, text);
        }

        Assert.DoesNotContain("password", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("host", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Empty_password_means_not_encrypted()
    {
        var file = PathOf("schema.yaml");
        _store.Write(file, Sample(), "");

        Assert.False(_store.IsEncrypted(file));
    }

    [Fact]
    public void Encrypted_export_hides_content_and_is_detected()
    {
        var file = PathOf("schema.yaml");
        _store.Write(file, Sample(), "pw");

        var bytes = File.ReadAllBytes(file);

        Assert.True(_store.IsEncrypted(file));
        Assert.DoesNotContain("CUSTOMER", Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public void Wrong_password_is_reported_without_partial_result()
    {
        var file = PathOf("schema.yaml");
        _store.Write(file, Sample(), "right");

        Assert.Throws<WrongPasswordException>(() => _store.Read(file, "wrong"));
    }

    [Fact]
    public void Encrypted_export_without_password_asks_for_one()
    {
        var file = PathOf("schema.yaml");
        _store.Write(file, Sample(), "right");

        Assert.Throws<PasswordRequiredException>(() => _store.Read(file, null));
    }

    [Fact]
    public void Tampered_encrypted_export_is_rejected()
    {
        var file = PathOf("schema.yaml");
        _store.Write(file, Sample(), "right");
        var bytes = File.ReadAllBytes(file);
        bytes[^1] ^= 0xFF;
        File.WriteAllBytes(file, bytes);

        Assert.Throws<WrongPasswordException>(() => _store.Read(file, "right"));
    }

    [Fact]
    public void Same_password_produces_different_files_each_time()
    {
        _store.Write(PathOf("1.yaml"), Sample(), "pw");
        _store.Write(PathOf("2.yaml"), Sample(), "pw");

        Assert.NotEqual(File.ReadAllBytes(PathOf("1.yaml")), File.ReadAllBytes(PathOf("2.yaml")));
    }
}
