using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Collections;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Desktop.Services;
using DbSchemaManager.Domain;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>第一層「來源類型」：實際資料庫或 YAML 資料夾。</summary>
public sealed record SourceCategoryOption(bool IsDatabase, string Label);

/// <summary>第二層「選擇來源」：專案的連線、手動輸入、目前專案 YAML 或指定其他資料夾。</summary>
public sealed record SourceChoice(string Label, SourceType Type, ConnectionSettings? Connection = null);

/// <summary>比對第一步其中一側（基準或目標）的來源選擇。</summary>
public sealed partial class SourceEditorViewModel : ObservableObject
{
    private readonly ProjectSettings? _project;
    private readonly SchemaSourceLoader _loader;
    private readonly IDialogService _dialogs;
    private Guid _tempConnectionId = Guid.NewGuid();

    public SourceEditorViewModel(
        string tag, string description, ProjectSettings? project,
        SchemaSourceLoader loader, IDialogService dialogs)
    {
        _project = project;
        _loader = loader;
        _dialogs = dialogs;
        _tag = tag;
        Description = description;

        Connections = project?.Connections ?? [];
        var db = Connections.Select(c => new SourceChoice(c.Name, SourceType.ProjectConnection, c)).ToList();
        db.Add(new("手動輸入...", SourceType.TempConnection));
        var yaml = new List<SourceChoice>();
        if (project is not null)
        {
            yaml.Add(new("目前專案 YAML", SourceType.ProjectFolder));
        }

        yaml.Add(new("指定其他資料夾...", SourceType.OtherFolder));
        _databaseChoices = db;
        _yamlChoices = yaml;
        _selectedCategory = Categories[0];
        _selectedChoice = db[0];
        _selectedType = db[0].Type;
        _selectedConnection = db[0].Connection;
        RefreshPassword();
    }

    public string Description { get; }

    [ObservableProperty] private string _tag;

    public IReadOnlyList<SourceCategoryOption> Categories { get; } =
        [new(true, "實際資料庫"), new(false, "YAML 資料夾")];

    private readonly IReadOnlyList<SourceChoice> _databaseChoices;
    private readonly IReadOnlyList<SourceChoice> _yamlChoices;

    public IReadOnlyList<ConnectionSettings> Connections { get; }

    [ObservableProperty] private SourceCategoryOption _selectedCategory;

    public IReadOnlyList<SourceChoice> Choices => SelectedCategory.IsDatabase ? _databaseChoices : _yamlChoices;

    [ObservableProperty] private SourceChoice? _selectedChoice;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProjectConnection), nameof(IsTempConnection), nameof(IsProjectFolder),
        nameof(IsOtherFolder), nameof(Hint), nameof(HasHint))]
    private SourceType _selectedType;

    public bool IsProjectConnection => SelectedType == SourceType.ProjectConnection;
    public bool IsTempConnection => SelectedType == SourceType.TempConnection;
    public bool IsProjectFolder => SelectedType == SourceType.ProjectFolder;
    public bool IsOtherFolder => SelectedType == SourceType.OtherFolder;

    /// <summary>「選擇來源」下方的說明：專案連線的資料庫種類，或專案 YAML 資料夾的位置。</summary>
    public string Hint => SelectedType switch
    {
        SourceType.ProjectConnection when SelectedConnection is { } c =>
            "資料庫：" + (Kinds.FirstOrDefault(k => k.Kind == c.Kind)?.Label ?? c.Kind.ToString()),
        SourceType.ProjectFolder => "位置：" + ProjectFolder,
        _ => "",
    };

    public bool HasHint => Hint.Length > 0;

    partial void OnSelectedCategoryChanged(SourceCategoryOption value)
    {
        // 先換清單再選第一項：ComboBox 換清單時會清除選取
        OnPropertyChanged(nameof(Choices));
        SelectedChoice = Choices[0];
    }

    partial void OnSelectedChoiceChanged(SourceChoice? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedConnection = value.Connection;
        SelectedType = value.Type;
    }

    public string ProjectFolder => _project?.YamlFolder ?? "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Hint), nameof(HasHint))]
    private ConnectionSettings? _selectedConnection;
    [ObservableProperty] private string _folderPath = "";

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

    // 密碼：資料庫連線
    [ObservableProperty] private string _password = "";
    [ObservableProperty] private bool _showPasswordBox;
    [ObservableProperty] private bool _passwordRemembered;

    /// <summary>密碼欄的連線名稱：專案的連線為連線名稱，手動輸入為「臨時連線」。</summary>
    private string PasswordConnectionName => IsProjectConnection ? SelectedConnection?.Name ?? "" : "臨時連線";

    public string PasswordLabel => $"{PasswordConnectionName} 的密碼";

    public string PasswordRememberedText => $"✓ 已輸入 {PasswordConnectionName} 的密碼（工具開著期間記住）";

    partial void OnSelectedTypeChanged(SourceType value)
    {
        Password = "";
        RefreshPassword();
    }

    partial void OnSelectedConnectionChanged(ConnectionSettings? value)
    {
        Password = "";
        RefreshPassword();
    }

    /// <summary>依目前選擇更新密碼欄：還沒輸入過就顯示輸入框，輸入過就顯示「已輸入」。</summary>
    public void RefreshPassword()
    {
        var source = TryBuildSource(out _);
        var isDatabase = SelectedType is SourceType.ProjectConnection or SourceType.TempConnection;
        ShowPasswordBox = source is null ? isDatabase : _loader.NeedsPassword(source);
        PasswordRemembered = source is not null && _loader.HasPassword(source);
        if (!ShowPasswordBox)
        {
            Password = "";
        }
        else if (Password.Length == 0 && source is not null)
        {
            Password = _loader.LastFailedPassword(source);
        }

        OnPropertyChanged(nameof(PasswordLabel));
        OnPropertyChanged(nameof(PasswordRememberedText));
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

    /// <summary>目前選擇的來源；資料不完整時為 null，<paramref name="error"/> 說明原因。</summary>
    public SchemaSource? TryBuildSource(out string error)
    {
        error = "";
        switch (SelectedType)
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

            default:
                if (string.IsNullOrWhiteSpace(FolderPath))
                {
                    error = "請選擇或輸入 YAML 資料夾";
                    return null;
                }

                return new FolderSource(FolderPath.Trim());
        }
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
            Type = SelectedType,
            ConnectionId = IsProjectConnection ? SelectedConnection?.Id : null,
            Connection = IsTempConnection ? ((DatabaseSource)source).Connection : null,
            Path = source is FolderSource f && IsOtherFolder ? f.Path : "",
            DisplayName = DisplayName,
        };
    }

    /// <summary>還原暫存清單記錄的來源；無法還原時（例如專案已沒有該連線）回傳原因。</summary>
    public string? Apply(SavedSource saved)
    {
        if (_project is null && saved.Type is SourceType.ProjectConnection or SourceType.ProjectFolder)
        {
            return "目前沒有選擇專案，不能使用專案的連線或 YAML 資料夾";
        }

        var choice = _databaseChoices.Concat(_yamlChoices).FirstOrDefault(c => c.Type == saved.Type
            && (saved.Type != SourceType.ProjectConnection || c.Connection?.Id == saved.ConnectionId));
        if (choice is null)
        {
            return $"專案已沒有連線「{saved.DisplayName}」";
        }

        SelectedCategory = Categories[_databaseChoices.Contains(choice) ? 0 : 1];
        SelectedChoice = choice;
        switch (saved.Type)
        {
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
        }

        RefreshPassword();
        return null;
    }

    /// <summary>顯示在比對結果上方與錯誤訊息中的來源名稱。</summary>
    public string DisplayName => SelectedType switch
    {
        SourceType.ProjectConnection => $"連線 {SelectedConnection?.Name}",
        SourceType.TempConnection => $"臨時連線 {TempHost}/{TempDatabase}",
        SourceType.ProjectFolder => $"YAML {ProjectFolder}",
        _ => $"YAML {FolderPath}",
    };
}
