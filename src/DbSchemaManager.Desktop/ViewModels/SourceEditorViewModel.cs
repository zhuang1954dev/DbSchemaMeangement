using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Collections;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Desktop.Services;
using DbSchemaManager.Domain;

namespace DbSchemaManager.Desktop.ViewModels;

public sealed record SourceTypeOption(SourceType Type, string Label);

/// <summary>比對第一步其中一側（基準或目標）的來源選擇。</summary>
public sealed partial class SourceEditorViewModel : ObservableObject
{
    private readonly ProjectSettings? _project;
    private readonly SchemaSourceLoader _loader;
    private readonly IDialogService _dialogs;
    private readonly ExportService _export;
    private Guid _tempConnectionId = Guid.NewGuid();

    public SourceEditorViewModel(
        string tag, string description, ProjectSettings? project,
        SchemaSourceLoader loader, ExportService export, IDialogService dialogs)
    {
        _project = project;
        _loader = loader;
        _export = export;
        _dialogs = dialogs;
        _tag = tag;
        Description = description;

        var types = new List<SourceTypeOption>();
        if (project is not null)
        {
            types.Add(new(SourceType.ProjectConnection, "專案的資料庫連線"));
        }

        types.Add(new(SourceType.TempConnection, "臨時指定的資料庫連線"));
        if (project is not null)
        {
            types.Add(new(SourceType.ProjectFolder, "專案的 YAML 資料夾"));
        }

        types.Add(new(SourceType.OtherFolder, "其他 YAML 資料夾"));
        types.Add(new(SourceType.ExportFile, "匯出檔"));
        Types = types;
        _selectedType = types[0];
        Connections = project?.Connections ?? [];
        _selectedConnection = Connections.FirstOrDefault();
        RefreshPassword();
    }

    public string Description { get; }

    [ObservableProperty] private string _tag;

    public IReadOnlyList<SourceTypeOption> Types { get; }

    public IReadOnlyList<ConnectionSettings> Connections { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProjectConnection), nameof(IsTempConnection), nameof(IsProjectFolder),
        nameof(IsOtherFolder), nameof(IsExportFile))]
    private SourceTypeOption _selectedType;

    public bool IsProjectConnection => SelectedType.Type == SourceType.ProjectConnection;
    public bool IsTempConnection => SelectedType.Type == SourceType.TempConnection;
    public bool IsProjectFolder => SelectedType.Type == SourceType.ProjectFolder;
    public bool IsOtherFolder => SelectedType.Type == SourceType.OtherFolder;
    public bool IsExportFile => SelectedType.Type == SourceType.ExportFile;

    public string ProjectFolder => _project?.YamlFolder ?? "";

    [ObservableProperty] private ConnectionSettings? _selectedConnection;
    [ObservableProperty] private string _folderPath = "";
    [ObservableProperty] private string _exportPath = "";

    // 臨時連線
    public IReadOnlyList<DatabaseKindOption> Kinds => DatabaseKindOption.All;
    public IReadOnlyList<OracleConnectByOption> OracleConnectByOptions => OracleConnectByOption.All;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTempSqlServer), nameof(IsTempOracle), nameof(TempHostLabel), nameof(TempDatabaseLabel), nameof(TempUsernameLabel))]
    private DatabaseKindOption _tempKind = DatabaseKindOption.All[0];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TempDatabaseLabel))]
    private OracleConnectByOption _tempOracleConnectBy = OracleConnectByOption.All[0];

    [ObservableProperty] private string _tempHost = "";
    [ObservableProperty] private string _tempPort = "";
    [ObservableProperty] private string _tempDatabase = "";
    [ObservableProperty] private string _tempUsername = "";
    [ObservableProperty] private bool _tempTrustServerCertificate;

    public bool IsTempSqlServer => TempKind.Kind == DatabaseKind.SqlServer;
    public bool IsTempOracle => TempKind.Kind == DatabaseKind.Oracle;
    public string TempHostLabel => IsTempSqlServer ? "Server" : "Host";
    public string TempDatabaseLabel => IsTempOracle ? TempOracleConnectBy.Label : "Database";

    public string TempUsernameLabel => TempKind.Kind switch
    {
        DatabaseKind.SqlServer => "Login",
        DatabaseKind.MySql => "User",
        _ => "Username",
    };

    // 密碼：資料庫連線與加密的匯出檔
    [ObservableProperty] private string _password = "";
    [ObservableProperty] private bool _showPasswordBox;
    [ObservableProperty] private bool _passwordRemembered;

    public string PasswordLabel => IsExportFile ? "匯出檔的密碼" : "連線的密碼";

    partial void OnSelectedTypeChanged(SourceTypeOption value)
    {
        Password = "";
        ExportStatus = "";
        OnPropertyChanged(nameof(PasswordLabel));
        RefreshPassword();
    }

    partial void OnSelectedConnectionChanged(ConnectionSettings? value) => RefreshPassword();

    partial void OnExportPathChanged(string value) => RefreshPassword();

    /// <summary>依目前選擇更新密碼欄：還沒輸入過就顯示輸入框，輸入過就顯示「已輸入」。</summary>
    public void RefreshPassword()
    {
        var source = TryBuildSource(out _);
        var isDatabase = SelectedType.Type is SourceType.ProjectConnection or SourceType.TempConnection;
        ShowPasswordBox = source is null ? isDatabase : _loader.NeedsPassword(source);
        PasswordRemembered = source is not null && _loader.HasPassword(source);
    }

    [RelayCommand]
    private void ReenterPassword()
    {
        if (TryBuildSource(out _) is { } source)
        {
            _loader.ForgetPassword(source);
        }

        Password = "";
        RefreshPassword();
    }

    [RelayCommand]
    private async Task BrowseFolderAsync()
    {
        if (await _dialogs.PickFolderAsync(FolderPath) is { } path)
        {
            FolderPath = path;
        }
    }

    [RelayCommand]
    private async Task BrowseExportAsync()
    {
        if (await _dialogs.PickFileAsync(ExportPath) is { } path)
        {
            ExportPath = path;
        }
    }

    /// <summary>目前選擇的來源；資料不完整時為 null，<paramref name="error"/> 說明原因。</summary>
    public SchemaSource? TryBuildSource(out string error)
    {
        error = "";
        switch (SelectedType.Type)
        {
            case SourceType.ProjectConnection:
                if (SelectedConnection is null)
                {
                    error = "請選擇連線（專案還沒有連線時，請先到「資料庫連線」新增）";
                    return null;
                }

                return new DatabaseSource(SelectedConnection);

            case SourceType.TempConnection:
                if (string.IsNullOrWhiteSpace(TempHost) || string.IsNullOrWhiteSpace(TempDatabase))
                {
                    error = $"請填寫 {TempHostLabel} 與 {TempDatabaseLabel}";
                    return null;
                }

                int? port = null;
                if (!string.IsNullOrWhiteSpace(TempPort))
                {
                    if (!int.TryParse(TempPort.Trim(), out var parsed) || parsed is < 1 or > 65535)
                    {
                        error = "Port 必須是 1 到 65535 的數字";
                        return null;
                    }

                    port = parsed;
                }

                return new DatabaseSource(new ConnectionSettings
                {
                    Id = _tempConnectionId,
                    Name = "臨時連線",
                    Kind = TempKind.Kind,
                    Host = TempHost.Trim(),
                    Port = port,
                    Database = TempDatabase.Trim(),
                    Username = TempUsername.Trim(),
                    TrustServerCertificate = IsTempSqlServer && TempTrustServerCertificate,
                    OracleConnectBy = IsTempOracle ? TempOracleConnectBy.Value : default,
                });

            case SourceType.ProjectFolder:
                return new FolderSource(_project!.YamlFolder);

            case SourceType.OtherFolder:
                if (string.IsNullOrWhiteSpace(FolderPath))
                {
                    error = "請選擇或輸入 YAML 資料夾";
                    return null;
                }

                return new FolderSource(FolderPath.Trim());

            default:
                if (string.IsNullOrWhiteSpace(ExportPath) || !File.Exists(ExportPath.Trim()))
                {
                    error = "請選擇存在的匯出檔";
                    return null;
                }

                return new ExportFileSource(ExportPath.Trim());
        }
    }

    // 匯出此來源
    [ObservableProperty] private string _exportStatus = "";
    [ObservableProperty] private bool _exportFailed;
    [ObservableProperty] private bool _isExporting;

    /// <summary>把目前所選來源的完整 schema 匯出成單一 YAML 檔，可選擇加密。</summary>
    [RelayCommand]
    private async Task ExportAsync()
    {
        ExportStatus = "";
        if (TryBuildSource(out var error) is not { } source)
        {
            SetExportError(error);
            return;
        }

        if (_loader.NeedsPassword(source) && Password.Length == 0)
        {
            SetExportError($"請先輸入{PasswordLabel}");
            return;
        }

        if (await _dialogs.AskExportOptionsAsync(DisplayName) is not { } options
            || await _dialogs.PickSaveFileAsync(SuggestedFileName()) is not { } path)
        {
            return;
        }

        IsExporting = true;
        try
        {
            await _export.ExportAsync(source, Password.Length == 0 ? null : Password, path, options.Password);
            Password = "";
            ExportFailed = false;
            ExportStatus = options.Password is null ? $"已匯出到 {path}" : $"已加密匯出到 {path}";
        }
        catch (WrongPasswordException)
        {
            SetExportError("匯出檔密碼錯誤，不能匯出");
        }
        catch (PasswordRequiredException)
        {
            SetExportError($"請先輸入{PasswordLabel}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            SetExportError($"匯出失敗：{ex.Message}");
        }
        finally
        {
            IsExporting = false;
            RefreshPassword();
        }
    }

    private void SetExportError(string message)
    {
        ExportFailed = true;
        ExportStatus = message;
    }

    /// <summary>存檔視窗預設的檔名：連線名稱、資料庫名稱或資料夾名稱加上 .yaml。</summary>
    private string SuggestedFileName()
    {
        var name = SelectedType.Type switch
        {
            SourceType.ProjectConnection => SelectedConnection?.Name,
            SourceType.TempConnection => TempDatabase,
            SourceType.ProjectFolder => Path.GetFileName(ProjectFolder.TrimEnd('/', '\\')),
            SourceType.OtherFolder => Path.GetFileName(FolderPath.Trim().TrimEnd('/', '\\')),
            _ => Path.GetFileNameWithoutExtension(ExportPath.Trim()) + "-export",
        };
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string((name ?? "").Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        return (safe.Length == 0 ? "schema" : safe) + ".yaml";
    }

    /// <summary>暫存清單記錄的來源；資料不完整時為 null。</summary>
    public SavedSource? ToSaved()
    {
        if (TryBuildSource(out _) is not { } source)
        {
            return null;
        }

        return new SavedSource
        {
            Type = SelectedType.Type,
            ConnectionId = IsProjectConnection ? SelectedConnection?.Id : null,
            Connection = IsTempConnection ? ((DatabaseSource)source).Connection : null,
            Path = source switch
            {
                FolderSource f when IsOtherFolder => f.Path,
                ExportFileSource e => e.Path,
                _ => "",
            },
            DisplayName = DisplayName,
        };
    }

    /// <summary>還原暫存清單記錄的來源；無法還原時（例如專案已沒有該連線）回傳原因。</summary>
    public string? Apply(SavedSource saved)
    {
        var type = Types.FirstOrDefault(t => t.Type == saved.Type);
        if (type is null)
        {
            return "目前沒有選擇專案，不能使用專案的連線或 YAML 資料夾";
        }

        SelectedType = type;
        switch (saved.Type)
        {
            case SourceType.ProjectConnection:
                SelectedConnection = Connections.FirstOrDefault(c => c.Id == saved.ConnectionId);
                if (SelectedConnection is null)
                {
                    return $"專案已沒有連線「{saved.DisplayName}」";
                }

                break;

            case SourceType.TempConnection when saved.Connection is { } c:
                _tempConnectionId = c.Id;
                TempKind = Kinds.FirstOrDefault(k => k.Kind == c.Kind) ?? Kinds[0];
                TempOracleConnectBy = OracleConnectByOptions.FirstOrDefault(o => o.Value == c.OracleConnectBy) ?? OracleConnectByOptions[0];
                TempHost = c.Host;
                TempPort = c.Port?.ToString() ?? "";
                TempDatabase = c.Database;
                TempUsername = c.Username;
                TempTrustServerCertificate = c.TrustServerCertificate;
                break;

            case SourceType.OtherFolder:
                FolderPath = saved.Path;
                break;

            case SourceType.ExportFile:
                ExportPath = saved.Path;
                break;
        }

        RefreshPassword();
        return null;
    }

    /// <summary>顯示在比對結果上方與錯誤訊息中的來源名稱。</summary>
    public string DisplayName => SelectedType.Type switch
    {
        SourceType.ProjectConnection => $"連線 {SelectedConnection?.Name}",
        SourceType.TempConnection => $"臨時連線 {TempHost}/{TempDatabase}",
        SourceType.ProjectFolder => $"YAML {ProjectFolder}",
        SourceType.OtherFolder => $"YAML {FolderPath}",
        _ => $"匯出檔 {Path.GetFileName(ExportPath)}",
    };
}
