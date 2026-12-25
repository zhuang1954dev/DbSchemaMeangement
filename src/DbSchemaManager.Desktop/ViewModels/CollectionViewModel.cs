using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Collections;
using DbSchemaManager.Application.Compare;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>收集清單的一列：在所屬的區塊內編號，可在同一區內上下移，也可以移出。</summary>
/// <param name="index">在區塊內的位置，從 0 開始。</param>
/// <param name="count">區塊的項目數。</param>
/// <param name="position">在整份清單中的位置。</param>
public sealed class CollectionRowViewModel(int index, int count, int position, DiffItem item)
{
    public int Index { get; } = index;
    public int Position { get; } = position;
    public string Number => (Index + 1).ToString();
    public DiffItem Item { get; } = item;
    public KindStyle Kind { get; } = KindStyle.Of(item.Difference.Kind);
    public string ObjectKind => item.Difference.ObjectKind.ToString();
    public string Name => item.Difference.ObjectName;

    public string ItemType => ItemNames.TypeOf(item.Difference);
    public string ItemName => ItemNames.NameOf(item.Difference);
    public bool IsManual => item.IsManual;
    public string? ManualReason => item.ManualReason;
    public bool CanMoveUp => Index > 0;
    public bool CanMoveDown => Index < count - 1;
}

/// <summary>收集清單的一區；清單沒有需手動處理的項目時只有一區，不顯示標題。</summary>
public sealed record CollectionZone(string Title, bool HasTitle, bool IsManual, IReadOnlyList<CollectionRowViewModel> Rows)
{
    public string Heading => $"{Title}（{Rows.Count}）";
    public bool IsEmpty => Rows.Count == 0;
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

    /// <summary>清單內容或暫存狀態改變。</summary>
    public event Action? StateChanged;

    [ObservableProperty] private CollectionActionsViewModel? _actions;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Rows))]
    private IReadOnlyList<CollectionZone> _zones = [];

    public IEnumerable<CollectionRowViewModel> Rows => Zones.SelectMany(z => z.Rows);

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
    private void MoveUp(CollectionRowViewModel row) => Shift(row, -1);

    [RelayCommand]
    private void MoveDown(CollectionRowViewModel row) => Shift(row, 1);

    /// <summary>移出時，第二步的勾選一起取消。</summary>
    [RelayCommand]
    private void Remove(CollectionRowViewModel row)
    {
        _diff.Selection.Set(row.Item, false);
        _diff.RefreshStates();
    }

    private void Shift(CollectionRowViewModel row, int offset)
    {
        var zone = Zones.First(z => z.IsManual == row.IsManual).Rows;
        Move(row, zone[row.Index + offset]);
    }

    /// <summary>把 <paramref name="from"/> 移到 <paramref name="to"/> 的位置；只能在同一區內移動。</summary>
    public void Move(CollectionRowViewModel from, CollectionRowViewModel to)
    {
        if (from.IsManual != to.IsManual)
        {
            return;
        }

        _diff.Selection.Move(from.Position, to.Position);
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
            SavedAt = now,
        });
        Name = name;
        _identity = new CollectionIdentity(_identity.Id, name, Signature(), now);
        NotifyState();
    }

    private void Refresh()
    {
        var selected = _diff.Selection.Selected;
        var all = selected.Select((item, position) => (item, position)).ToList();
        var manual = all.Where(x => x.item.IsManual).ToList();
        Zones = manual.Count == 0
            ? [new("由工具執行", false, false, RowsOf(all))]
            : [new("由工具執行", true, false, RowsOf(all.Except(manual).ToList())), new("需手動處理", true, true, RowsOf(manual))];
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(IsEmpty));
        NotifyState();
    }

    private static List<CollectionRowViewModel> RowsOf(IReadOnlyList<(DiffItem Item, int Position)> items) =>
        items.Select((x, i) => new CollectionRowViewModel(i, items.Count, x.Position, x.Item)).ToList();

    private void NotifyState()
    {
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(IsSaved));
        OnPropertyChanged(nameof(SaveState));
        StateChanged?.Invoke();
    }

    private string EffectiveName() => string.IsNullOrWhiteSpace(Name) ? _defaultName : Name.Trim();

    /// <summary>名稱、順序與勾選狀態；與暫存時不同就要重新暫存。</summary>
    private string Signature() => string.Join('\n',
        EffectiveName(),
        string.Join('\t', _diff.Selection.Selected.Select(i => i.Key)));
}
