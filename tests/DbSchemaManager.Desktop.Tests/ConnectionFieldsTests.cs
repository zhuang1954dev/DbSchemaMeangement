using System.ComponentModel;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Desktop.ViewModels;
using DbSchemaManager.Domain;

namespace DbSchemaManager.Desktop.Tests;

/// <summary>畫面上的連線欄位。</summary>
public interface IConnectionForm
{
    INotifyPropertyChanged Source { get; }
    DatabaseKindOption Kind { get; set; }
    OracleConnectByOption OracleConnectBy { get; set; }
    string Host { get; set; }
    string Port { get; set; }
    string Database { get; set; }
    string Username { get; set; }
    bool TrustServerCertificate { get; set; }
    bool IsSqlServer { get; }
    bool IsOracle { get; }
    string HostLabel { get; }
    string DatabaseLabel { get; }
    string UsernameLabel { get; }
}

/// <summary>「資料庫連線」頁與比對第一步的「手動輸入...」共同的連線欄位行為。</summary>
public abstract class ConnectionFieldsTests
{
    protected abstract IConnectionForm Form { get; }

    /// <summary>「Port 填錯」時的完整訊息。</summary>
    protected abstract string PortError { get; }

    /// <summary>以目前的欄位建立連線；不能建立時 Connection 為 null，Error 是顯示的訊息。</summary>
    protected abstract (ConnectionSettings? Connection, string Error) Build();

    /// <summary>把已存的連線填回欄位。</summary>
    protected abstract void Load(ConnectionSettings connection);

    protected void Fill(DatabaseKind kind = DatabaseKind.SqlServer)
    {
        Form.Kind = DatabaseKindOption.All.Single(k => k.Kind == kind);
        Form.Host = "h";
        Form.Database = "d";
    }

    [Theory]
    [InlineData(DatabaseKind.SqlServer, "Server", "Database", "Login")]
    [InlineData(DatabaseKind.MySql, "Host", "Database", "User")]
    [InlineData(DatabaseKind.PostgreSql, "Host", "Database", "Username")]
    [InlineData(DatabaseKind.Oracle, "Host", "Service Name", "Username")]
    public void Labels_follow_the_database_kind(DatabaseKind kind, string host, string database, string username)
    {
        Fill(kind);

        Assert.Equal((host, database, username), (Form.HostLabel, Form.DatabaseLabel, Form.UsernameLabel));
        Assert.Equal(kind == DatabaseKind.SqlServer, Form.IsSqlServer);
        Assert.Equal(kind == DatabaseKind.Oracle, Form.IsOracle);
    }

    [Fact]
    public void Oracle_database_label_follows_the_connect_by_option()
    {
        Fill(DatabaseKind.Oracle);

        Form.OracleConnectBy = OracleConnectByOption.All.Single(o => o.Value == OracleConnectBy.Sid);

        Assert.Equal("SID", Form.DatabaseLabel);
    }

    [Fact]
    public void Changing_an_option_notifies_the_labels()
    {
        var changed = new List<string>();
        Form.Source.PropertyChanged += (_, e) => changed.Add(e.PropertyName!.Replace("Temp", ""));

        Fill(DatabaseKind.Oracle);
        Assert.Superset(new HashSet<string> { "IsSqlServer", "IsOracle", "HostLabel", "DatabaseLabel", "UsernameLabel" }, changed.ToHashSet());

        changed.Clear();
        Form.OracleConnectBy = OracleConnectByOption.All.Single(o => o.Value == OracleConnectBy.Sid);
        Assert.Contains("DatabaseLabel", changed);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("  ", null)]
    [InlineData(" 1433 ", 1433)]
    [InlineData("1", 1)]
    [InlineData("65535", 65535)]
    public void Port_is_optional(string text, int? expected)
    {
        Fill();
        Form.Port = text;

        Assert.Equal(expected, Build().Connection!.Port);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("65536")]
    [InlineData("-1")]
    [InlineData("abc")]
    public void Invalid_port_is_refused(string text)
    {
        Fill();
        Form.Port = text;

        Assert.Equal((null, PortError), Build());
    }

    [Fact]
    public void Surrounding_spaces_are_removed()
    {
        Fill();
        Form.Host = " h ";
        Form.Database = " d ";
        Form.Username = " u ";

        var c = Build().Connection!;

        Assert.Equal(("h", "d", "u"), (c.Host, c.Database, c.Username));
    }

    [Fact]
    public void Username_is_optional()
    {
        Fill();

        Assert.Equal("", Build().Connection!.Username);
    }

    [Theory]
    [InlineData(DatabaseKind.SqlServer, true, OracleConnectBy.ServiceName)]
    [InlineData(DatabaseKind.PostgreSql, false, OracleConnectBy.ServiceName)]
    [InlineData(DatabaseKind.Oracle, false, OracleConnectBy.Sid)]
    public void Options_of_other_databases_are_not_saved(DatabaseKind kind, bool trust, OracleConnectBy connectBy)
    {
        Fill(kind);
        Form.TrustServerCertificate = true;
        Form.OracleConnectBy = OracleConnectByOption.All.Single(o => o.Value == OracleConnectBy.Sid);

        var c = Build().Connection!;

        Assert.Equal((kind, trust, connectBy), (c.Kind, c.TrustServerCertificate, c.OracleConnectBy));
    }

    [Theory]
    [InlineData(DatabaseKind.SqlServer, 1444, true, OracleConnectBy.ServiceName)]
    [InlineData(DatabaseKind.MySql, null, false, OracleConnectBy.ServiceName)]
    [InlineData(DatabaseKind.Oracle, 1522, false, OracleConnectBy.Sid)]
    public void Saved_connection_is_loaded_back(DatabaseKind kind, int? port, bool trust, OracleConnectBy connectBy)
    {
        var saved = new ConnectionSettings
        {
            Name = "臨時連線", Kind = kind, Host = "host", Port = port, Database = "db", Username = "user",
            TrustServerCertificate = trust, OracleConnectBy = connectBy,
        };

        Load(saved);

        Assert.Equal(port?.ToString() ?? "", Form.Port);
        Assert.Equal(saved, Build().Connection);
    }
}
