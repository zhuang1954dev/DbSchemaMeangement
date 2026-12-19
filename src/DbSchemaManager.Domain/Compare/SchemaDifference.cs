using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Domain.Compare;

public enum SchemaObjectKind
{
    Table,
    View,
    Procedure,
    Function,
    Trigger,
    Type,
}

public enum SchemaChildKind
{
    /// <summary>view、stored procedure、function、trigger、type 的定義文字。</summary>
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

    /// <summary>無法自動換算，需手動處理。</summary>
    ManualHandling,
}

/// <summary>
/// 比對結果的一列。<see cref="ChildKind"/> 為 null 時是物件本身（table 的新增、刪除，或有子項差異而為「修改」）；
/// 否則是物件底下的一個子項差異。<see cref="BaseText"/>、<see cref="TargetText"/> 是該列在兩邊的內容摘要，
/// 程式物件的定義則是完整定義文字。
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
    ConstraintKind? ConstraintType = null);
