using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Projects;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Desktop.ViewModels;
using DbSchemaManager.Domain;

namespace DbSchemaManager.Desktop.Tests;

/// <summary>「資料庫連線」頁：以「儲存設定」建立連線。</summary>
public class ConnectionsPageTests : ConnectionFieldsTests
{
    private readonly ProjectSettings _project = new() { Name = "P" };
    private readonly ConnectionsViewModel _page;

    public ConnectionsPageTests()
    {
        var store = new FakeSettings(new AppSettings { Projects = [_project] });
        _page = new ConnectionsViewModel(
            new ProjectService(store, store), new ConnectionTestService([], new PasswordCache()), new FakeDialogs(), _project.Id)
        {
            Name = "ERP",
        };
    }

    protected override ConnectionFieldsViewModel Form => _page.Fields;

    protected override (ConnectionSettings? Connection, string Error) Build()
    {
        _page.SaveCommand.Execute(null);
        return _page.Status == "已儲存" ? (Assert.Single(_project.Connections), "") : (null, _page.Status);
    }

    protected override void Load(ConnectionSettings connection)
    {
        _project.Connections.Add(connection);
        _page.EditCommand.Execute(new ConnectionRow(connection));
    }

    [Fact]
    public void Only_the_name_is_required()
    {
        Assert.Equal("", Build().Connection!.Host);

        _page.Name = " ";
        Assert.Equal((null, "請輸入連線名稱"), Build());
    }

    [Fact]
    public void New_clears_every_field()
    {
        Load(new ConnectionSettings
        {
            Name = "ORA", Kind = DatabaseKind.Oracle, Host = "h", Port = 1, Database = "d", Username = "u",
            TrustServerCertificate = true, OracleConnectBy = OracleConnectBy.Sid,
        });
        Assert.Equal("編輯連線：ORA", _page.FormTitle);

        _page.NewCommand.Execute(null);

        Assert.Equal(("新增連線", "", ""), (_page.FormTitle, _page.Name, _page.Status));
        Assert.Equal(("", "", "", ""), (Form.Host, Form.Port, Form.Database, Form.Username));
        Assert.Equal(DatabaseKind.SqlServer, Form.Kind.Kind);
        Assert.Equal(OracleConnectBy.ServiceName, Form.OracleConnectBy.Value);
        Assert.False(Form.TrustServerCertificate);
    }
}
