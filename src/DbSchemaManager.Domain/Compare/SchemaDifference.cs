using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Domain.Compare;

/// <summary>依使用關係排列：前面的類型會被後面的使用；差異清單與「全選」都依這個順序。</summary>
public enum SchemaObjectKind
{
    Sequence,
    Table,
    View,
    Procedure,
    Function,
    Package,
    Trigger,
    Type,
}

public enum SchemaChildKind
{
    /// <summary>table 以外的物件的定義文字。</summary>
    Definition,
    Column,
    Index,
    PrimaryKey,
    ForeignKey,
    Constraint,
}

/// <summary>差異的比對結果：基準有、目標沒有為 <see cref="Added"/>（要新增到目標）。</summary>
public enum DifferenceKind
{
    Added,
    Removed,
    Modified,
}

public enum DifferenceRestriction
{
    None,

    /// <summary>刪除 table、刪除 column：不產生 SQL（不支援 DROP）。</summary>
    UnsupportedDrop,

    /// <summary>YAML 多出來的 sequence：工具不刪除，由使用者自行刪除檔案。</summary>
    ManualDelete,

    /// <summary>型別無法換算成目標資料庫的型別：不產生 SQL。</summary>
    NotConvertible,
}

/// <summary>同一個 column 同時有可以由工具執行與需手動處理的差異時，拆成兩項；這是該項包含的部分。</summary>
public enum ColumnPart
{
    /// <summary>只有描述。</summary>
    Description,

    /// <summary>型別、大小與 nullable；描述也不同時一併包含。</summary>
    Type,
    Identity,

    /// <summary>virtual column 的運算式與型別。</summary>
    Expression,
}

/// <summary>
/// 比對結果的一列。<see cref="ChildKind"/> 為 null 時是物件本身（table 的新增、刪除，或有子項差異而為「修改」）；
/// 否則是物件底下的一個子項差異。<see cref="BaseText"/>、<see cref="TargetText"/> 是該列在兩邊的內容摘要，
/// 程式物件的定義則是完整定義文字。<see cref="ManualReason"/> 不為 null 時需手動處理（ADR 0008）：工具產生 SQL，但不執行。
/// </summary>
public sealed record SchemaDifference(
    SchemaObjectKind ObjectKind,
    string ObjectName,
    SchemaChildKind? ChildKind,
    string? ChildName,
    DifferenceKind Kind,
    string? BaseText = null,
    string? TargetText = null,
    DifferenceRestriction Restriction = DifferenceRestriction.None,
    ConstraintKind? ConstraintType = null,
    ColumnPart? Part = null,
    string? ManualReason = null);
