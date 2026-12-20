using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Collections;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Domain.Compare;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>收集清單的一列：依清單順序編號，可上下移與移出。</summary>
public sealed class CollectionRowViewModel(int index, int count, DiffItem item)
{
    public int Index { get; } = index;
    public string Number => (Index + 1).ToString();
    public DiffItem Item { get; } = item;
    public KindStyle Kind { get; } = KindStyle.Of(item.Difference.Kind);
    public string ObjectKind => item.Difference.ObjectKind.ToString();
    public string Name => item.Difference.ObjectName;

    /// <summary>名稱下方的子項：整個 table 為「（資料表）」，程式物件為「（定義）」，其他只寫子項名稱。</summary>
    public string ChildLabel => item.Difference.ChildKind switch
    {
        null => "（資料表）",
        SchemaChildKind.Definition => "（定義）",
        _ => item.Difference.ChildName ?? "",
    };
    public bool CanMoveUp => Index > 0;
    public bool CanMoveDown => Index < count - 1;
}

/// <summary>暫存清單的身分：同一個比對頁再次暫存時覆蓋同一份。</summary>
public sealed record CollectionIdentity(Guid Id, string Name, string? Signature, DateTimeOffset? SavedAt);

/// <summary>比對第三步：收集清單的順序與暫存。</summary>
public sealed partial class CollectionViewModel : ObservableObject
{
    private readonly DiffViewModel _diff;
    private readonly ICollectionStore _store;
    private readonly Guid? _projectId;
    private readonly SavedSource _base;
    private readonly SavedSource _target;
    private readonly string _defaultName;
    private CollectionIdentity _identity;

    public CollectionViewModel(
        DiffViewModel diff, ICollectionStore store, Guid? projectId,
        SavedSource baseSource, SavedSource targetSource, CollectionIdentity identity, bool restored)
    {
        _diff = diff;
        _store = store;
        _projectId = projectId;
        _base = baseSource;
        _target = targetSource;
        _defaultName = $"{baseSource.DisplayName} → {targetSource.DisplayName}";
        _identity = identity;
        _name = identity.Name;

        // 從暫存清單完整還原時，目前的內容就是暫存的內容
        if (restored)
        {
            _identity = identity with { Signature = Signature() };
        }

        diff.Changed += Refresh;
        Refresh();
    }

    public CollectionIdentity Identity => _identity;

    [ObservableProperty] private ObservableCollection<CollectionRowViewModel> _rows = [];

    [ObservableProperty] private string _name;

    public int Count => _diff.Selection.Selected.Count;

    public bool IsEmpty => Count == 0;

    public bool IsDirty => _identity.Signature != Signature();

    public bool CanSave => Count > 0 && IsDirty;

    public bool IsSaved => _identity.Signature is not null && !IsDirty;

    public string SaveState => _identity.Signature is null ? "● 尚未暫存"
        : IsDirty ? "● 已變更，尚未暫存"
        : $"✓ 已暫存 {_identity.SavedAt!.Value.ToLocalTime():yyyy/MM/dd HH:mm}";

    partial void OnNameChanged(string value) => NotifyState();

    [RelayCommand]
    private void MoveUp(CollectionRowViewModel row) => Move(row.Index, row.Index - 1);

    [RelayCommand]
    private void MoveDown(CollectionRowViewModel row) => Move(row.Index, row.Index + 1);

    /// <summary>移出時，第二步的勾選一起取消。</summary>
    [RelayCommand]
    private void Remove(CollectionRowViewModel row)
    {
        _diff.Selection.Set(row.Item, false);
        _diff.RefreshStates();
    }

    public void Move(int from, int to)
    {
        _diff.Selection.Move(from, to);
        Refresh();
    }

    [RelayCommand]
    private void Save()
    {
        if (!CanSave)
        {
            return;
        }

        var name = EffectiveName();
        var now = DateTimeOffset.Now;
        _store.Save(_projectId, new SavedCollection
        {
            Id = _identity.Id,
            Name = name,
            Base = _base,
            Target = _target,
            Items = _diff.Selection.Selected.Select(i => i.Key).ToList(),
            Hidden = _diff.Selection.Items.Where(i => i.IsHidden).Select(i => i.Key).ToList(),
            SavedAt = now,
        });
        Name = name;
        _identity = new CollectionIdentity(_identity.Id, name, Signature(), now);
        NotifyState();
    }

    private void Refresh()
    {
        var selected = _diff.Selection.Selected;
        Rows = new ObservableCollection<CollectionRowViewModel>(
            selected.Select((item, i) => new CollectionRowViewModel(i, selected.Count, item)));
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(IsEmpty));
        NotifyState();
    }

    private void NotifyState()
    {
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(IsSaved));
        OnPropertyChanged(nameof(SaveState));
    }

    private string EffectiveName() => string.IsNullOrWhiteSpace(Name) ? _defaultName : Name.Trim();

    /// <summary>名稱、順序、勾選與隱藏狀態；與暫存時不同就要重新暫存。</summary>
    private string Signature() => string.Join('\n',
        EffectiveName(),
        string.Join('\t', _diff.Selection.Selected.Select(i => i.Key)),
        string.Join('\t', _diff.Selection.Items.Where(i => i.IsHidden).Select(i => i.Key).Order(StringComparer.Ordinal)));
}
