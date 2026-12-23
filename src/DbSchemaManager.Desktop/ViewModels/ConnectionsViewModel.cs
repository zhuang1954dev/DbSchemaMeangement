using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Desktop.Services;
using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Projects;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;

namespace DbSchemaManager.Desktop.ViewModels;

public sealed partial class ConnectionsViewModel : PageViewModel
{
    private readonly ProjectService _projects;
    private readonly ConnectionTestService _tester;
    private readonly IDialogService _dialogs;
    private readonly Guid _projectId;
    private Guid _editingId = Guid.NewGuid();

    public ConnectionsViewModel(
        ProjectService projects, ConnectionTestService tester, IDialogService dialogs, Guid projectId)
    {
        _projects = projects;
        _tester = tester;
        _dialogs = dialogs;
        _projectId = projectId;
        Reload();
    }

    public override string Title => "資料庫連線";

    public ObservableCollection<ConnectionRow> Connections { get; } = [];

    public IReadOnlyList<DatabaseKindOption> Kinds => DatabaseKindOption.All;

    [ObservableProperty] private string _formTitle = "新增連線";
    [ObservableProperty] private string _name = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSqlServer), nameof(IsOracle), nameof(HostLabel), nameof(DatabaseLabel), nameof(UsernameLabel))]
    private DatabaseKindOption _kind = DatabaseKindOption.All[0];

    [ObservableProperty] private bool _trustServerCertificate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DatabaseLabel))]
    private OracleConnectByOption _oracleConnectBy = OracleConnectByOption.All[0];
    [ObservableProperty] private string _host = "";
    [ObservableProperty] private string _port = "";
    [ObservableProperty] private string _database = "";
    [ObservableProperty] private string _username = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _isBusy;

    public bool IsSqlServer => Kind.Kind == DatabaseKind.SqlServer;

    public bool IsOracle => Kind.Kind == DatabaseKind.Oracle;

    public IReadOnlyList<OracleConnectByOption> OracleConnectByOptions => OracleConnectByOption.All;

    public string HostLabel => Kind.Kind == DatabaseKind.SqlServer ? "Server" : "Host";

    public string DatabaseLabel => IsOracle ? OracleConnectBy.Label : "Database";

    public string UsernameLabel => Kind.Kind switch
    {
        DatabaseKind.SqlServer => "Login",
        DatabaseKind.MySql => "User",
        _ => "Username",
    };

    [RelayCommand]
    private void New()
    {
        _editingId = Guid.NewGuid();
        FormTitle = "新增連線";
        Name = Host = Port = Database = Username = Status = "";
        Kind = DatabaseKindOption.All[0];
        TrustServerCertificate = false;
        OracleConnectBy = OracleConnectByOption.All[0];
    }

    [RelayCommand]
    private void Edit(ConnectionRow row)
    {
        var c = row.Settings;
        _editingId = c.Id;
        FormTitle = $"編輯連線：{c.Name}";
        Name = c.Name;
        Kind = DatabaseKindOption.All.First(o => o.Kind == c.Kind);
        Host = c.Host;
        Port = c.Port?.ToString() ?? "";
        Database = c.Database;
        Username = c.Username;
        TrustServerCertificate = c.TrustServerCertificate;
        OracleConnectBy = OracleConnectByOption.All.First(o => o.Value == c.OracleConnectBy);
        Status = "";
    }

    [RelayCommand]
    private async Task DeleteAsync(ConnectionRow row)
    {
        if (!await _dialogs.ConfirmAsync("刪除連線", $"確定要刪除連線「{row.Settings.Name}」嗎？"))
        {
            return;
        }

        _projects.DeleteConnection(_projectId, row.Settings.Id);
        _tester.Forget(row.Settings.Id);
        if (_editingId == row.Settings.Id)
        {
            New();
        }

        Reload();
    }

    [RelayCommand]
    private void Save()
    {
        if (BuildConnection() is not { } connection)
        {
            return;
        }

        _projects.SaveConnection(_projectId, connection);
        FormTitle = $"編輯連線：{connection.Name}";
        Status = "已儲存";
        Reload();
    }

    [RelayCommand]
    private async Task TestAsync()
    {
        if (BuildConnection() is not { } connection)
        {
            return;
        }

        if (!_tester.IsSupported(connection.Kind))
        {
            Status = $"尚未支援 {Kind.Label} 的測試連線";
            return;
        }

        string? password = null;
        if (_tester.NeedsPassword(connection.Id))
        {
            password = await _dialogs.AskPasswordAsync(connection.Name, _tester.LastFailedPassword(connection.Id));
            if (password is null)
            {
                return;
            }
        }

        IsBusy = true;
        Status = "連線中…";
        try
        {
            var result = await _tester.TestAsync(connection, password);
            Status = result.Success ? "連線成功" : $"連線失敗：{result.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private ConnectionSettings? BuildConnection()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            Status = "請輸入連線名稱";
            return null;
        }

        int? port = null;
        if (!string.IsNullOrWhiteSpace(Port))
        {
            if (!int.TryParse(Port.Trim(), out var value) || value is < 1 or > 65535)
            {
                Status = "Port 必須是 1～65535 的數字";
                return null;
            }

            port = value;
        }

        return new ConnectionSettings
        {
            Id = _editingId,
            Name = Name.Trim(),
            Kind = Kind.Kind,
            Host = Host.Trim(),
            Port = port,
            Database = Database.Trim(),
            Username = Username.Trim(),
            TrustServerCertificate = IsSqlServer && TrustServerCertificate,
            OracleConnectBy = IsOracle ? OracleConnectBy.Value : default,
        };
    }

    private void Reload()
    {
        Connections.Clear();
        var project = _projects.Projects.First(p => p.Id == _projectId);
        foreach (var c in project.Connections)
        {
            Connections.Add(new ConnectionRow(c));
        }
    }
}
