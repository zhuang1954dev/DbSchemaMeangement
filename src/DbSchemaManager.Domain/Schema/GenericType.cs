namespace DbSchemaManager.Domain.Schema;

/// <summary>通用型別（YAML 的 <c>type</c>）；對照表沒有的型別為 <see cref="Other"/>。</summary>
public enum GenericType
{
    SmallInt,
    Int,
    BigInt,
    Decimal,
    Float,
    Double,
    Boolean,
    String,
    Text,
    Date,
    Time,
    DateTime,
    DateTimeOffset,
    Binary,
    Guid,
    Json,
    Xml,
    Other,
}
