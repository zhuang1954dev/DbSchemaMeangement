namespace DbSchemaManager.Domain.Schema;

/// <summary>
/// column 的型別：<see cref="DbType"/> 是讀到的原始型別，<see cref="Type"/> 是依對照表換算的通用型別。
/// <see cref="Length"/> 只用於字串與二進位型別；<see cref="Precision"/>、<see cref="Scale"/> 只用於數值型別；
/// <see cref="Unicode"/> 只用於字串型別。
/// </summary>
public sealed record ColumnType(
    string DbType,
    GenericType Type,
    int? Length = null,
    int? Precision = null,
    int? Scale = null,
    bool? Unicode = null);
