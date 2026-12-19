using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Git;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Desktop.Services;
using DbSchemaManager.Domain;

namespace DbSchemaManager.Desktop.ViewModels;

public enum SourceType
{
    ProjectConnection,
    TempConnection,
    ProjectFolder,
    OtherFolder,
    GitVersion,
    ExportFile,
}

public sealed record SourceTypeOption(SourceType Type, string Label);

public sealed record CommitOption(string Hash, string Label);

/// <summary>比對第一步其中一側（基準或目標）的來源選擇。</summary>
public sealed partial class SourceEditorViewModel : ObservableObject
{
    private readonly ProjectSettings? _project;
    private readonly SchemaSourceLoader _loader;
    private readonly IGitService _git;
    private readonly IDialogService _dialogs;
    private readonly Guid _tempConnectionId = Guid.NewGuid();

    public SourceEditorViewModel(
        string tag, string description, ProjectSettings? project,
        SchemaSourceLoader loader, IGitService git, IDialogService dialogs)
    {
        _project = project;
        _loader = loader;
        _git = git;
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
        if (project is not null && git.IsInRepository(project.YamlFolder))
        {
            types.Add(new(SourceType.GitVersion, "專案 YAML 資料夾的 git 版本"));
        }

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

    public ObservableCollection<CommitOption> Commits { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProjectConnection), nameof(IsTempConnection), nameof(IsProjectFolder),
        nameof(IsOtherFolder), nameof(IsGitVersion), nameof(IsExportFile))]
    private SourceTypeOption _selectedType;

    public bool IsProjectConnection => SelectedType.Type == SourceType.ProjectConnection;
    public bool IsTempConnection => SelectedType.Type == SourceType.TempConnection;
    public bool IsProjectFolder => SelectedType.Type == SourceType.ProjectFolder;
    public bool IsOtherFolder => SelectedType.Type == SourceType.OtherFolder;
    public bool IsGitVersion => SelectedType.Type == SourceType.GitVersion;
    public bool IsExportFile => SelectedType.Type == SourceType.ExportFile;

    public string ProjectFolder => _project?.YamlFolder ?? "";

    [ObservableProperty] private ConnectionSettings? _selectedConnection;
    [ObservableProperty] private CommitOption? _selectedCommit;
    [ObservableProperty] private string _folderPath = "";
    [ObservableProperty] private string _exportPath = "";
    [ObservableProperty] private string _gitHint = "";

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
        if (value.Type == SourceType.GitVersion)
        {
            LoadCommits();
        }

        Password = "";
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

    private void LoadCommits()
    {
        Commits.Clear();
        GitHint = "";
        try
        {
            foreach (var c in _git.GetHistory(_project!.YamlFolder))
            {
                Commits.Add(new CommitOption(c.Hash, $"{c.Hash[..Math.Min(7, c.Hash.Length)]}  {c.Subject}  （{c.Author}，{c.Date.LocalDateTime:yyyy-MM-dd HH:mm}）"));
            }
        }
        catch (Exception ex) when (ex is GitCommandException or NotInGitRepositoryException)
        {
            GitHint = ex.Message;
            return;
        }

        SelectedCommit = Commits.FirstOrDefault();
        GitHint = Commits.Count == 0 ? "這個資料夾還沒有 commit" : "只列出有修改這個資料夾的 commit";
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

            case SourceType.GitVersion:
                if (SelectedCommit is null)
                {
                    error = "請選擇 git 版本";
                    return null;
                }

                return new GitVersionSource(_project!.YamlFolder, SelectedCommit.Hash);

            default:
                if (string.IsNullOrWhiteSpace(ExportPath) || !File.Exists(ExportPath.Trim()))
                {
                    error = "請選擇存在的匯出檔";
                    return null;
                }

                return new ExportFileSource(ExportPath.Trim());
        }
    }

    /// <summary>顯示在比對結果上方與錯誤訊息中的來源名稱。</summary>
    public string DisplayName => SelectedType.Type switch
    {
        SourceType.ProjectConnection => $"連線 {SelectedConnection?.Name}",
        SourceType.TempConnection => $"臨時連線 {TempHost}/{TempDatabase}",
        SourceType.ProjectFolder => $"YAML {ProjectFolder}",
        SourceType.OtherFolder => $"YAML {FolderPath}",
        SourceType.GitVersion => $"Git {SelectedCommit?.Hash[..Math.Min(7, SelectedCommit.Hash.Length)]}",
        _ => $"匯出檔 {Path.GetFileName(ExportPath)}",
    };
}
