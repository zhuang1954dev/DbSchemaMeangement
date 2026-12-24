using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Collections;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Desktop.Services;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>第一層「來源類型」：實際資料庫或 YAML 資料夾。</summary>
public sealed record SourceCategoryOption(bool IsDatabase, string Label);

/// <summary>第二層「選擇來源」：專案的連線、手動輸入、目前專案 YAML 或指定其他資料夾。</summary>
public sealed record SourceChoice(string Label, SourceType Type, ConnectionSettings? Connection = null);

/// <summary>比對第一步其中一側（基準或目標）的來源選擇。</summary>
public sealed partial class SourceEditorViewModel : ObservableObject
{
    private readonly ProjectSettings? _project;
    private readonly IDialogService _dialogs;
    private Guid _tempConnectionId = Guid.NewGuid();

    public SourceEditorViewModel(
        string tag, string description, ProjectSettings? project,
        SchemaSourceLoader loader, IDialogService dialogs)
    {
        _project = project;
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
        PasswordField = new PasswordFieldViewModel(loader.Passwords, PasswordTarget);
        PasswordField.Refresh();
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
            "資料庫：" + DatabaseKindOption.LabelOf(c.Kind),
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

    /// <summary>「手動輸入...」的連線欄位。</summary>
    public ConnectionFieldsViewModel TempFields { get; } = new();

    public PasswordFieldViewModel PasswordField { get; }

    partial void OnSelectedTypeChanged(SourceType value) => PasswordField.Reset();

    partial void OnSelectedConnectionChanged(ConnectionSettings? value) => PasswordField.Reset();

    /// <summary>來源是資料庫時才需要密碼；連線名稱為專案的連線名稱，手動輸入為「臨時連線」。</summary>
    private PasswordTarget? PasswordTarget() => SelectedType is SourceType.ProjectConnection or SourceType.TempConnection
        ? new(IsProjectConnection ? SelectedConnection?.Name ?? "" : "臨時連線", (TryBuildSource(out _) as DatabaseSource)?.Connection.Id)
        : null;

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
                if (string.IsNullOrWhiteSpace(TempFields.Host) || string.IsNullOrWhiteSpace(TempFields.Database))
                {
                    error = $"請填寫 {TempFields.HostLabel} 與 {TempFields.DatabaseLabel}";
                    return null;
                }

                return TempFields.TryBuild(_tempConnectionId, "臨時連線", out error) is { } connection
                    ? new DatabaseSource(connection)
                    : null;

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
                TempFields.Load(c);
                break;

            case SourceType.OtherFolder:
                FolderPath = saved.Path;
                break;
        }

        PasswordField.Refresh();
        return null;
    }

    /// <summary>顯示在比對結果上方與錯誤訊息中的來源名稱。</summary>
    public string DisplayName => SelectedType switch
    {
        SourceType.ProjectConnection => $"連線 {SelectedConnection?.Name}",
        SourceType.TempConnection => $"臨時連線 {TempFields.Host}/{TempFields.Database}",
        SourceType.ProjectFolder => $"YAML {ProjectFolder}",
        _ => $"YAML {FolderPath}",
    };
}
