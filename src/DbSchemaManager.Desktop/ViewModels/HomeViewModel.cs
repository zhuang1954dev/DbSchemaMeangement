using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Collections;
using DbSchemaManager.Desktop.Services;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>首頁暫存清單的一列。</summary>
public sealed record SavedCollectionRow(SavedCollection Collection)
{
    public string Name => Collection.Name;
    public string Pair => $"{Collection.Base.DisplayName} → {Collection.Target.DisplayName}";
    public int Count => Collection.Items.Count;
    public string SavedAt => Collection.SavedAt.ToLocalTime().ToString("yyyy/MM/dd HH:mm");
}

public sealed partial class HomeViewModel : PageViewModel
{
    private readonly Action _startCompare;
    private readonly Action _startBrowse;
    private readonly Func<SavedCollection, Task> _load;
    private readonly ICollectionStore _store;
    private readonly Guid? _projectId;
    private readonly IDialogService _dialogs;

    public HomeViewModel(
        Action startCompare, Action startBrowse, Func<SavedCollection, Task> load,
        ICollectionStore store, Guid? projectId, IDialogService dialogs)
    {
        _startCompare = startCompare;
        _startBrowse = startBrowse;
        _load = load;
        _store = store;
        _projectId = projectId;
        _dialogs = dialogs;
        Refresh();
    }

    public override string Title => "首頁";

    public ObservableCollection<SavedCollectionRow> SavedCollections { get; } = [];

    public bool HasNoSaved => SavedCollections.Count == 0;

    [RelayCommand]
    private void StartCompare() => _startCompare();

    [RelayCommand]
    private void StartBrowse() => _startBrowse();

    [RelayCommand]
    private Task LoadAsync(SavedCollectionRow row) => _load(row.Collection);

    [RelayCommand]
    private async Task DeleteAsync(SavedCollectionRow row)
    {
        if (!await _dialogs.ConfirmAsync("刪除暫存清單", $"確定刪除「{row.Name}」？刪除後無法復原。"))
        {
            return;
        }

        _store.Delete(_projectId, row.Collection.Id);
        Refresh();
    }

    private void Refresh()
    {
        SavedCollections.Clear();
        foreach (var c in _store.List(_projectId))
        {
            SavedCollections.Add(new SavedCollectionRow(c));
        }

        OnPropertyChanged(nameof(HasNoSaved));
    }
}
