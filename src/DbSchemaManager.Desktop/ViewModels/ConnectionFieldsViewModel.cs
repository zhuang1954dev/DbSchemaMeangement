using CommunityToolkit.Mvvm.ComponentModel;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>連線欄位與隨資料庫類型改變的標籤；必填規則由使用它的畫面決定。</summary>
public sealed partial class ConnectionFieldsViewModel : ObservableObject
{
    public IReadOnlyList<DatabaseKindOption> Kinds => DatabaseKindOption.All;

    public IReadOnlyList<OracleConnectByOption> OracleConnectByOptions => OracleConnectByOption.All;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSqlServer), nameof(IsOracle), nameof(HostLabel), nameof(DatabaseLabel), nameof(UsernameLabel))]
    private DatabaseKindOption _kind = DatabaseKindOption.All[0];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DatabaseLabel))]
    private OracleConnectByOption _oracleConnectBy = OracleConnectByOption.All[0];

    [ObservableProperty] private string _host = "";
    [ObservableProperty] private string _port = "";
    [ObservableProperty] private string _database = "";
    [ObservableProperty] private string _username = "";
    [ObservableProperty] private bool _trustServerCertificate;

    public bool IsSqlServer => Kind.Kind == DatabaseKind.SqlServer;

    public bool IsOracle => Kind.Kind == DatabaseKind.Oracle;

    public string HostLabel => IsSqlServer ? "Server" : "Host";

    public string DatabaseLabel => IsOracle ? OracleConnectBy.Label : "Database";

    public string UsernameLabel => Kind.Kind switch
    {
        DatabaseKind.SqlServer => "Login",
        DatabaseKind.MySql => "User",
        _ => "Username",
    };

    /// <summary>填入已存的連線；填入新的 <see cref="ConnectionSettings"/> 會恢復成預設值。</summary>
    public void Load(ConnectionSettings connection)
    {
        Kind = DatabaseKindOption.All.First(o => o.Kind == connection.Kind);
        OracleConnectBy = OracleConnectByOption.All.First(o => o.Value == connection.OracleConnectBy);
        Host = connection.Host;
        Port = connection.Port?.ToString() ?? "";
        Database = connection.Database;
        Username = connection.Username;
        TrustServerCertificate = connection.TrustServerCertificate;
    }

    /// <summary>去除前後空白後建立連線，不儲存其他資料庫類型的選項；Port 填錯時為 null，<paramref name="error"/> 說明原因。</summary>
    public ConnectionSettings? TryBuild(Guid id, string name, out string error)
    {
        error = "";
        int? port = null;
        if (!string.IsNullOrWhiteSpace(Port))
        {
            if (!int.TryParse(Port.Trim(), out var value) || value is < 1 or > 65535)
            {
                error = "Port 必須是 1～65535 的數字";
                return null;
            }

            port = value;
        }

        return new ConnectionSettings
        {
            Id = id,
            Name = name,
            Kind = Kind.Kind,
            Host = Host.Trim(),
            Port = port,
            Database = Database.Trim(),
            Username = Username.Trim(),
            TrustServerCertificate = IsSqlServer && TrustServerCertificate,
            OracleConnectBy = IsOracle ? OracleConnectBy.Value : default,
        };
    }
}
