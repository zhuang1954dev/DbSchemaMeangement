using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Desktop.Services;
using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Projects;
using DbSchemaManager.Application.Settings;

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

    public ConnectionFieldsViewModel Fields { get; } = new();

    [ObservableProperty] private string _formTitle = "新增連線";
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _isBusy;

    [RelayCommand]
    private void New()
    {
        _editingId = Guid.NewGuid();
        FormTitle = "新增連線";
        Name = Status = "";
        Fields.Load(new ConnectionSettings());
    }

    [RelayCommand]
    private void Edit(ConnectionRow row)
    {
        var c = row.Settings;
        _editingId = c.Id;
        FormTitle = $"編輯連線：{c.Name}";
        Name = c.Name;
        Fields.Load(c);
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
            Status = $"尚未支援 {Fields.Kind.Label} 的測試連線";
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

        var connection = Fields.TryBuild(_editingId, Name.Trim(), out var error);
        if (connection is null)
        {
            Status = error;
        }

        return connection;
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
