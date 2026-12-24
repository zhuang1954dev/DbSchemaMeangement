using DbSchemaManager.Application.Collections;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Desktop.ViewModels;
using DbSchemaManager.Domain;

namespace DbSchemaManager.Desktop.Tests;

/// <summary>比對第一步的「手動輸入...」。</summary>
public class ManualConnectionTests : ConnectionFieldsTests
{
    private readonly SourceEditorViewModel _side = new(
        "基準", "", null, new SchemaSourceLoader([], new FakeFolders(), new PasswordCache()), new FakeDialogs());

    protected override ConnectionFieldsViewModel Form => _side.TempFields;

    protected override (ConnectionSettings? Connection, string Error) Build()
    {
        var source = _side.TryBuildSource(out var error);
        return ((source as DatabaseSource)?.Connection, error);
    }

    protected override void Load(ConnectionSettings connection) =>
        Assert.Null(_side.Apply(new SavedSource { Type = SourceType.TempConnection, Connection = connection }));

    [Theory]
    [InlineData(DatabaseKind.SqlServer, "請填寫 Server 與 Database")]
    [InlineData(DatabaseKind.Oracle, "請填寫 Host 與 Service Name")]
    public void Host_and_database_are_required(DatabaseKind kind, string error)
    {
        Fill(kind);
        Form.Host = " ";
        Assert.Equal((null, error), Build());

        Fill(kind);
        Form.Database = "";
        Form.Port = "abc";
        Assert.Equal((null, error), Build());
    }

    [Fact]
    public void Display_name_shows_the_host_and_database()
    {
        Fill();

        Assert.Equal("臨時連線 h/d", _side.DisplayName);
        Assert.Equal("臨時連線", Build().Connection!.Name);
    }

    [Fact]
    public void Connection_keeps_the_same_id_while_editing()
    {
        Fill();
        var id = Build().Connection!.Id;

        Form.Host = "other";

        Assert.Equal(id, Build().Connection!.Id);
    }
}
