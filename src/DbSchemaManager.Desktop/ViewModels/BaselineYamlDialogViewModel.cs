using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Browse;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Desktop.Services;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>連線選單的一項，例如「ERP Production · SQL Server」。</summary>
public sealed record BaselineConnectionOption(ConnectionSettings Connection)
{
    public string Label => $"{Connection.Name} · {DatabaseKindOption.LabelOf(Connection.Kind)}";
}

/// <summary>「從資料庫建立基準版 YAML」視窗：選專案的資料庫連線、輸入密碼後建立；失敗時視窗不關閉並顯示錯誤。</summary>
public sealed partial class BaselineYamlDialogViewModel : ObservableObject
{
    private readonly BaselineYamlService _service;
    private readonly string _folder;
    private readonly IDialogService _dialogs;

    public BaselineYamlDialogViewModel(BaselineYamlService service, ProjectSettings project, IDialogService dialogs)
    {
        _service = service;
        _dialogs = dialogs;
        _folder = project.YamlFolder;
        Description = $"讀取資料庫的結構，存到專案 YAML 資料夾 {project.YamlFolder}。";
        Connections = project.Connections.Select(c => new BaselineConnectionOption(c)).ToList();
        _selectedConnection = Connections.FirstOrDefault();
        RefreshPassword();
    }

    /// <summary>建立成功後通知視窗關閉。</summary>
    public event Action? Created;

    public string Description { get; }

    public IReadOnlyList<BaselineConnectionOption> Connections { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PasswordLabel), nameof(PasswordRememberedText), nameof(CanCreate))]
    private BaselineConnectionOption? _selectedConnection;

    [ObservableProperty] private string _password = "";
    [ObservableProperty] private bool _showPasswordBox;
    [ObservableProperty] private bool _passwordRemembered;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string _error = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCreate))]
    private bool _isBusy;

    private string ConnectionName => SelectedConnection?.Connection.Name ?? "";

    public string PasswordLabel => $"{ConnectionName} 的密碼";

    public string PasswordRememberedText => $"✓ 已輸入 {ConnectionName} 的密碼（工具開著期間記住）";

    public bool HasError => Error.Length > 0;

    public bool CanCreate => SelectedConnection is not null && !IsBusy;

    partial void OnSelectedConnectionChanged(BaselineConnectionOption? value)
    {
        Password = "";
        Error = "";
        RefreshPassword();
    }

    private void RefreshPassword()
    {
        var connection = SelectedConnection?.Connection;
        ShowPasswordBox = connection is not null && _service.NeedsPassword(connection);
        PasswordRemembered = connection is not null && _service.HasPassword(connection);
        if (ShowPasswordBox && Password.Length == 0)
        {
            Password = _service.LastFailedPassword(connection!);
        }
        else if (!ShowPasswordBox)
        {
            Password = "";
        }

    }

    [RelayCommand]
    private void ReenterPassword()
    {
        if (SelectedConnection is { } option)
        {
            _service.ForgetPassword(option.Connection);
        }

        Password = "";
        RefreshPassword();
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        if (SelectedConnection is not { } option || IsBusy)
        {
            return;
        }

        if (ShowPasswordBox && Password.Length == 0)
        {
            Error = $"請輸入 {option.Connection.Name} 的密碼";
            return;
        }

        IsBusy = true;
        Error = "";
        try
        {
            var created = await _service.CreateAsync(_folder, option.Connection, ShowPasswordBox ? Password : null,
                (schema, conflicts) => _dialogs.AskKeepAsync(new KeepObjectsDialogViewModel(schema, conflicts)));
            if (created is not null)
            {
                Created?.Invoke();
            }
        }
        catch (PasswordRequiredException)
        {
            Error = $"請輸入 {option.Connection.Name} 的密碼";
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
        finally
        {
            IsBusy = false;
            RefreshPassword();
        }
    }
}
