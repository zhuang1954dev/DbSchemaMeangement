using DbSchemaManager.Domain.Compare;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>
/// 樹的展開、收合與選取。一開始全部收合，只看得到物件類型；物件展開時，底下的分類預設展開。
/// </summary>
public sealed class TreeState
{
    private readonly HashSet<string> _collapsed = [];
    private readonly HashSet<string> _expanded = [];
    private string? _selectedKey;

    public TreeState() => CollapseObjectKinds();

    /// <summary>展開或收合之後通知，讓樹重新組成清單。</summary>
    public event Action? Changed;

    /// <summary>物件類型或分類是否收合。</summary>
    public bool IsCollapsed(string key) => _collapsed.Contains(key);

    /// <summary>物件是否展開。</summary>
    public bool IsExpanded(string key) => _expanded.Contains(key);

    public void ToggleCollapsed(string key) => Toggle(_collapsed, key);

    public void ToggleExpanded(string key) => Toggle(_expanded, key);

    /// <summary>展開到物件：列出每個物件，物件底下的分類與子項不展開。</summary>
    public void ExpandAll()
    {
        foreach (var kind in Enum.GetValues<SchemaObjectKind>())
        {
            _collapsed.Remove(kind.ToString());
        }

        _expanded.Clear();
        Changed?.Invoke();
    }

    /// <summary>全部收合到物件類型。</summary>
    public void CollapseAll()
    {
        _expanded.Clear();
        CollapseObjectKinds();
        Changed?.Invoke();
    }

    public void Select(string key, IEnumerable<DiffRow> rows)
    {
        _selectedKey = key;
        MarkSelected(rows);
    }

    /// <summary>標示選取的列；清單重新組成後，選取的列仍在清單中時保留標示。</summary>
    public void MarkSelected(IEnumerable<DiffRow> rows)
    {
        foreach (var row in rows)
        {
            row.IsSelected = _selectedKey is not null && row.Key == _selectedKey;
        }
    }

    private void Toggle(HashSet<string> keys, string key)
    {
        if (!keys.Remove(key))
        {
            keys.Add(key);
        }

        Changed?.Invoke();
    }

    private void CollapseObjectKinds()
    {
        foreach (var kind in Enum.GetValues<SchemaObjectKind>())
        {
            _collapsed.Add(kind.ToString());
        }
    }
}
