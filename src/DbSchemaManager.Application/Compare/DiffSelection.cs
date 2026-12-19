using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;

namespace DbSchemaManager.Application.Compare;

/// <summary>差異清單中可勾選的一項。</summary>
public sealed class DiffItem
{
    internal DiffItem(int id, SchemaDifference difference)
    {
        Id = id;
        Difference = difference;
        (BlockedTag, BlockedReason) = Block(difference);
    }

    public int Id { get; }

    public SchemaDifference Difference { get; }

    /// <summary>重新比對後仍能對應到同一個差異的識別字串；暫存清單以此記錄勾選與隱藏。</summary>
    public string Key => KeyOf(Difference);

    public bool IsSelected { get; internal set; }

    /// <summary>使用者隱藏的項目：一般不顯示，也不能勾選。</summary>
    public bool IsHidden { get; internal set; }

    /// <summary>差異說明，例如 <c>Length：100 → 200</c>；搜尋時也會比對。</summary>
    public string Hint { get; internal set; } = "";

    /// <summary>需手動處理，或刪除 table、column（不支援 DROP）：不能勾選。</summary>
    public bool IsBlocked => BlockedTag is not null;

    /// <summary>名稱後顯示的標籤：「需手動處理」或「不支援 DROP」。</summary>
    public string? BlockedTag { get; }

    public string? BlockedReason { get; }

    /// <summary>「子項類型 · 名稱」，例如 <c>Column · Email</c>。</summary>
    public string Label => Difference.ChildKind switch
    {
        null => "整個 Table",
        SchemaChildKind.Definition => "定義",
        SchemaChildKind.Column => $"Column · {Difference.ChildName}",
        SchemaChildKind.Index => $"Index · {Difference.ChildName}",
        SchemaChildKind.PrimaryKey => $"Primary Key · {Difference.ChildName}",
        SchemaChildKind.ForeignKey => $"Foreign Key · {Difference.ChildName}",
        _ => $"Constraint ({Difference.ConstraintType}) · {Difference.ChildName}",
    };

    public static string KeyOf(SchemaDifference d) =>
        string.Join('|', d.ObjectKind, d.ObjectName, d.ChildKind, d.ConstraintType, d.ChildName, d.Kind);

    private static (string?, string?) Block(SchemaDifference d) => d.Restriction switch
    {
        DifferenceRestriction.ManualHandling => ("需手動處理", "型別無法換算成目標資料庫的型別（通用型別為 other），請手動處理"),
        DifferenceRestriction.UnsupportedDrop when d.ChildKind is null => ("不支援 DROP", "目標有、基準沒有的 table：不支援 DROP TABLE，不會產生 SQL"),
        DifferenceRestriction.UnsupportedDrop => ("不支援 DROP", "目標有、基準沒有的 column：不支援 DROP COLUMN，不會產生 SQL"),
        _ => (null, null),
    };
}

/// <param name="Search">比對物件名稱、子項與兩邊的內容，不分大小寫；空白時不篩選。</param>
/// <param name="ShowHidden">false 時不包含已隱藏的項目。</param>
public sealed record DiffFilter(
    string Search = "", DifferenceKind? Kind = null, SchemaObjectKind? ObjectKind = null, bool ShowHidden = false)
{
    public bool Matches(DiffItem item)
    {
        var d = item.Difference;
        return (ShowHidden || !item.IsHidden)
               && (Kind is null || d.Kind == Kind)
               && (ObjectKind is null || d.ObjectKind == ObjectKind)
               && (string.IsNullOrWhiteSpace(Search)
                   || string.Join('\n', d.ObjectName, item.Label, item.Hint, d.BaseText, d.TargetText)
                       .Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>差異項目與勾選狀態；勾選的項目依勾選順序排列，就是收集清單的順序。</summary>
public sealed class DiffSelection
{
    private readonly List<DiffItem> _selected = [];

    /// <param name="hint">產生每一項的差異說明；null 時不產生。</param>
    public DiffSelection(IReadOnlyList<SchemaDifference> differences, Func<SchemaDifference, string>? hint = null)
    {
        var id = 0;
        var items = new List<DiffItem>();
        var objectKinds = new Dictionary<(SchemaObjectKind, string), DifferenceKind>();
        foreach (var d in differences)
        {
            // 有子項差異的 table 以一列「修改」表示，本身不能勾選
            if (d is { ObjectKind: SchemaObjectKind.Table, ChildKind: null, Kind: DifferenceKind.Modified })
            {
                objectKinds[(d.ObjectKind, d.ObjectName)] = DifferenceKind.Modified;
                continue;
            }

            items.Add(new DiffItem(id++, d) { Hint = hint?.Invoke(d) ?? "" });
            objectKinds.TryAdd((d.ObjectKind, d.ObjectName), d.Kind);
        }

        Items = items;
        ObjectKinds = objectKinds;
    }

    public IReadOnlyList<DiffItem> Items { get; }

    /// <summary>物件層級的差異類型：有子項差異的 table 為修改；其他為該物件唯一一項的差異類型。</summary>
    public IReadOnlyDictionary<(SchemaObjectKind Kind, string Name), DifferenceKind> ObjectKinds { get; }

    /// <summary>已勾選的項目，依勾選順序。</summary>
    public IReadOnlyList<DiffItem> Selected => _selected;

    public int Count(DifferenceKind kind) => Items.Count(i => i.Difference.Kind == kind);

    public int BlockedCount => Items.Count(i => i.IsBlocked);

    public int HiddenCount => Items.Count(i => i.IsHidden);

    /// <summary>勾選或取消；不能勾選與已隱藏的項目會被忽略。取消後再勾選會排到清單最後。</summary>
    public void Set(DiffItem item, bool selected)
    {
        if (item.IsBlocked || (selected && item.IsHidden) || item.IsSelected == selected)
        {
            return;
        }

        item.IsSelected = selected;
        if (selected)
        {
            _selected.Add(item);
        }
        else
        {
            _selected.Remove(item);
        }
    }

    public void SetRange(IEnumerable<DiffItem> items, bool selected)
    {
        foreach (var item in items.ToList())
        {
            Set(item, selected);
        }
    }

    /// <summary>把已勾選的第 <paramref name="from"/> 項移到第 <paramref name="to"/> 項的位置。</summary>
    public void Move(int from, int to)
    {
        if (from == to || from < 0 || to < 0 || from >= _selected.Count || to >= _selected.Count)
        {
            return;
        }

        var item = _selected[from];
        _selected.RemoveAt(from);
        _selected.Insert(to, item);
    }

    /// <summary>底下沒有任何已勾選的項目時才能隱藏。</summary>
    public static bool CanHide(IEnumerable<DiffItem> items)
    {
        var list = items.ToList();
        return list.Any(i => !i.IsHidden) && list.All(i => !i.IsSelected);
    }

    /// <summary>隱藏一組項目；底下有已勾選的項目時不隱藏，回傳 false。</summary>
    public bool Hide(IEnumerable<DiffItem> items)
    {
        var list = items.ToList();
        if (!CanHide(list))
        {
            return false;
        }

        foreach (var item in list)
        {
            item.IsHidden = true;
        }

        return true;
    }

    public void Unhide(IEnumerable<DiffItem> items)
    {
        foreach (var item in items)
        {
            item.IsHidden = false;
        }
    }

    /// <summary>
    /// 依暫存清單的識別字串還原勾選順序與隱藏狀態；原本的勾選與隱藏會先清除。
    /// 回傳重新比對後已不存在、或已不能勾選的項目數。
    /// </summary>
    public int Restore(IEnumerable<string> selectedKeys, IEnumerable<string> hiddenKeys)
    {
        foreach (var item in Items)
        {
            item.IsSelected = false;
            item.IsHidden = false;
        }

        _selected.Clear();
        var byKey = Items.GroupBy(i => i.Key).ToDictionary(g => g.Key, g => g.First());
        var missing = 0;
        foreach (var key in selectedKeys)
        {
            if (byKey.TryGetValue(key, out var item) && !item.IsBlocked && !item.IsSelected)
            {
                Set(item, true);
            }
            else
            {
                missing++;
            }
        }

        foreach (var key in hiddenKeys)
        {
            if (byKey.TryGetValue(key, out var item) && !item.IsSelected)
            {
                item.IsHidden = true;
            }
        }

        return missing;
    }

    /// <summary>
    /// 一組項目的勾選狀態：全部可勾選的都勾了為 true、都沒勾為 false、部分勾選為 null；
    /// 沒有任何可勾選的項目時為 false。已隱藏的項目不計。
    /// </summary>
    public static bool? StateOf(IEnumerable<DiffItem> items)
    {
        var pickable = items.Where(i => !i.IsBlocked && !i.IsHidden).ToList();
        var on = pickable.Count(i => i.IsSelected);
        return on == 0 ? false : on == pickable.Count ? true : null;
    }
}
