using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>table 對照的一格。</summary>
public sealed record KeepCell(string Text, IBrush Background);

/// <summary>程式物件定義的一行。</summary>
public sealed record KeepLine(string Number, IReadOnlyList<TextSegment> Segments, IBrush Background, IBrush Highlight);

/// <summary>一組中的一個物件：欄位標題的「保留 <see cref="Name"/>」與這一欄的內容。</summary>
public sealed partial class KeepOption(KeepGroup group, SchemaObjectKey key, string name, string origin,
    IReadOnlyList<KeepCell> cells, IReadOnlyList<KeepLine> lines) : ObservableObject
{
    public SchemaObjectKey Key { get; } = key;
    public string Name { get; } = name;
    public string Label { get; } = $"保留 {name}";

    /// <summary>物件的來源，例如「（收集清單）」；不需要區分時為空字串。</summary>
    public string Origin { get; } = origin.Length > 0 ? $"（{origin}）" : "";

    public IReadOnlyList<KeepCell> Cells { get; } = cells;
    public IReadOnlyList<KeepLine> Lines { get; } = lines;

    [ObservableProperty] private bool _isPicked;

    [RelayCommand]
    private void Pick() => group.Pick(this);
}

/// <summary>名稱只差大小寫的一組物件；<see cref="Heading"/> 是同類型第一組上方的物件類型，其他組為空字串。</summary>
public sealed partial class KeepGroup : ObservableObject
{
    private static readonly IBrush Transparent = Brush.Parse("#00ffffff");
    private static readonly IBrush Different = Brush.Parse("#f7ecce");
    private static readonly IBrush First = Brush.Parse("#e1f0e6");
    private static readonly IBrush Second = Brush.Parse("#f6e1de");
    private static readonly IBrush Missing = Brush.Parse("#efede8");
    private static readonly IBrush FirstHighlight = Brush.Parse("#b9dcc6");
    private static readonly IBrush SecondHighlight = Brush.Parse("#ecc0ba");

    private readonly KeepObjectsDialogViewModel _owner;

    public KeepGroup(KeepObjectsDialogViewModel owner, DatabaseSchema schema, CaseConflict conflict, string heading,
        Func<SchemaObjectKey, string> origin)
    {
        _owner = owner;
        Heading = heading;
        IsTable = conflict.Kind == SchemaObjectKind.Table;

        var rows = IsTable ? CaseConflictDetails.Rows(schema, conflict) : [];
        var lines = IsTable ? [] : CaseConflictDetails.Lines(schema, conflict);
        RowNames = rows.Select(r => new KeepCell(r.Name, BackgroundOf(r.Mark))).ToList();

        // 畫面上的名稱不顯示 schema；差別在 schema 名稱的大小寫時才保留
        var names = conflict.Names.Select(ObjectNames.WithoutSchema).ToList();
        if (names.Distinct().Count() < names.Count)
        {
            names = conflict.Names.ToList();
        }

        Options = conflict.Names.Select((n, i) =>
        {
            var key = new SchemaObjectKey(conflict.Kind, n);
            return new KeepOption(this, key, names[i], origin(key),
                rows.Select(r => new KeepCell(r.Values[i], BackgroundOf(r.Mark))).ToList(),
                IsTable ? [] : lines[i].Select(l => new KeepLine(l.Number?.ToString() ?? "", l.Segments, BackgroundOf(l.Mark),
                    l.Mark == ConflictMark.FirstOnly ? FirstHighlight : SecondHighlight)).ToList());
        }).ToList();
        Name = string.Join(" / ", names);
        Title = $"{conflict.Kind}  {Name}";
    }

    public string Heading { get; }
    public bool HasHeading => Heading.Length > 0;
    public string Name { get; }
    public string Title { get; }
    public bool IsTable { get; }
    public IReadOnlyList<KeepCell> RowNames { get; }
    public IReadOnlyList<KeepOption> Options { get; }

    public KeepOption? Picked => Options.FirstOrDefault(o => o.IsPicked);

    public bool IsDone => Picked is not null;

    [ObservableProperty] private bool _isSelected;

    [RelayCommand]
    private void Select() => _owner.Selected = this;

    public void Pick(KeepOption option)
    {
        foreach (var o in Options)
        {
            o.IsPicked = o == option;
        }

        OnPropertyChanged(nameof(IsDone));
        _owner.Refresh();
    }

    private static IBrush BackgroundOf(ConflictMark mark) => mark switch
    {
        ConflictMark.Different => Different,
        ConflictMark.FirstOnly => First,
        ConflictMark.SecondOnly => Second,
        ConflictMark.Missing => Missing,
        _ => Transparent,
    };
}

/// <summary>「選擇要保留的物件」視窗：名稱只差大小寫的物件，每一組左右對照差異並選一個保留。</summary>
public sealed partial class KeepObjectsDialogViewModel : ObservableObject
{
    /// <param name="origin">物件的來源；null 時不顯示。</param>
    public KeepObjectsDialogViewModel(
        DatabaseSchema schema, IReadOnlyList<CaseConflict> conflicts, Func<SchemaObjectKey, string>? origin = null)
    {
        Groups = conflicts
            .Select((c, i) => new KeepGroup(this, schema, c,
                i == 0 || conflicts[i - 1].Kind != c.Kind ? c.Kind.ToString() : "", origin ?? (_ => "")))
            .ToList();
        _selected = Groups[0];
        _selected.IsSelected = true;
    }

    public IReadOnlyList<KeepGroup> Groups { get; }

    [ObservableProperty] private KeepGroup _selected;

    public string Progress => $"已選擇 {Groups.Count(g => g.IsDone)} / {Groups.Count}";

    public bool CanConfirm => Groups.All(g => g.IsDone);

    public IReadOnlyList<SchemaObjectKey> Kept => Groups.Select(g => g.Picked!.Key).ToList();

    partial void OnSelectedChanged(KeepGroup? oldValue, KeepGroup newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsSelected = false;
        }

        newValue.IsSelected = true;
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(CanConfirm));
    }
}
