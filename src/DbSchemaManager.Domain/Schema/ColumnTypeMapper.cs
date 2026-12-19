using System.Text.RegularExpressions;

namespace DbSchemaManager.Domain.Schema;

/// <summary>依對照表把各資料庫的原始型別換算成通用型別；對照表沒有的型別記成 <see cref="GenericType.Other"/>。</summary>
public static partial class ColumnTypeMapper
{
    private enum Size
    {
        None,
        Length,
        PrecisionScale,
    }

    private readonly record struct Entry(GenericType Type, Size Size = Size.None, bool? Unicode = null);

    public static ColumnType Map(DatabaseKind kind, string dbType, int? length = null, int? precision = null, int? scale = null)
    {
        var key = Normalize(dbType);
        var table = kind switch
        {
            DatabaseKind.SqlServer => SqlServer,
            DatabaseKind.MySql => MySql,
            DatabaseKind.PostgreSql => PostgreSql,
            DatabaseKind.Oracle => Oracle,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        if (!table.TryGetValue(key, out var entry))
        {
            return new ColumnType(dbType, GenericType.Other);
        }

        // SQL Server 的 varchar(max)、nvarchar(max)、varbinary(max) 以 length = -1 表示
        if (entry.Size == Size.Length && length == -1)
        {
            var type = entry.Type == GenericType.Binary ? GenericType.Binary : GenericType.Text;
            return new ColumnType(dbType, type, Unicode: entry.Unicode);
        }

        // Oracle 的整數以 NUMBER(p, 0) 表示
        var generic = kind == DatabaseKind.Oracle && key == "number" ? OracleNumber(precision, scale) : entry.Type;

        return entry.Size switch
        {
            Size.Length => new ColumnType(dbType, generic, Length: length, Unicode: entry.Unicode),
            Size.PrecisionScale => new ColumnType(dbType, generic, Precision: precision, Scale: scale),
            _ => new ColumnType(dbType, generic, Unicode: entry.Unicode),
        };
    }

    private static GenericType OracleNumber(int? precision, int? scale)
    {
        if (precision is null || (scale ?? 0) != 0)
        {
            return GenericType.Decimal;
        }

        return precision switch
        {
            <= 4 => GenericType.SmallInt,
            <= 9 => GenericType.Int,
            <= 18 => GenericType.BigInt,
            _ => GenericType.Decimal,
        };
    }

    private static string Normalize(string dbType) =>
        Whitespace().Replace(Parenthesized().Replace(dbType.Trim().ToLowerInvariant(), ""), " ").Trim();

    [GeneratedRegex(@"\(.*?\)")]
    private static partial Regex Parenthesized();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    private static readonly Dictionary<string, Entry> SqlServer = new()
    {
        ["tinyint"] = new(GenericType.SmallInt),
        ["smallint"] = new(GenericType.SmallInt),
        ["int"] = new(GenericType.Int),
        ["bigint"] = new(GenericType.BigInt),
        ["bit"] = new(GenericType.Boolean),
        ["decimal"] = new(GenericType.Decimal, Size.PrecisionScale),
        ["numeric"] = new(GenericType.Decimal, Size.PrecisionScale),
        ["money"] = new(GenericType.Decimal),
        ["smallmoney"] = new(GenericType.Decimal),
        ["real"] = new(GenericType.Float),
        ["float"] = new(GenericType.Double),
        ["char"] = new(GenericType.String, Size.Length, false),
        ["varchar"] = new(GenericType.String, Size.Length, false),
        ["nchar"] = new(GenericType.String, Size.Length, true),
        ["nvarchar"] = new(GenericType.String, Size.Length, true),
        ["text"] = new(GenericType.Text, Unicode: false),
        ["ntext"] = new(GenericType.Text, Unicode: true),
        ["date"] = new(GenericType.Date),
        ["time"] = new(GenericType.Time),
        ["smalldatetime"] = new(GenericType.DateTime),
        ["datetime"] = new(GenericType.DateTime),
        ["datetime2"] = new(GenericType.DateTime),
        ["datetimeoffset"] = new(GenericType.DateTimeOffset),
        ["binary"] = new(GenericType.Binary, Size.Length),
        ["varbinary"] = new(GenericType.Binary, Size.Length),
        ["image"] = new(GenericType.Binary),
        ["uniqueidentifier"] = new(GenericType.Guid),
        ["xml"] = new(GenericType.Xml),
    };

    // MySQL/MariaDB 沒有獨立的 Unicode 字串型別，字串一律記為 unicode = true
    private static readonly Dictionary<string, Entry> MySql = new()
    {
        ["tinyint"] = new(GenericType.SmallInt),
        ["smallint"] = new(GenericType.SmallInt),
        ["year"] = new(GenericType.SmallInt),
        ["mediumint"] = new(GenericType.Int),
        ["int"] = new(GenericType.Int),
        ["integer"] = new(GenericType.Int),
        ["bigint"] = new(GenericType.BigInt),
        ["bit"] = new(GenericType.Boolean),
        ["bool"] = new(GenericType.Boolean),
        ["boolean"] = new(GenericType.Boolean),
        ["decimal"] = new(GenericType.Decimal, Size.PrecisionScale),
        ["numeric"] = new(GenericType.Decimal, Size.PrecisionScale),
        ["float"] = new(GenericType.Float),
        ["double"] = new(GenericType.Double),
        ["char"] = new(GenericType.String, Size.Length, true),
        ["varchar"] = new(GenericType.String, Size.Length, true),
        ["tinytext"] = new(GenericType.Text, Unicode: true),
        ["text"] = new(GenericType.Text, Unicode: true),
        ["mediumtext"] = new(GenericType.Text, Unicode: true),
        ["longtext"] = new(GenericType.Text, Unicode: true),
        ["date"] = new(GenericType.Date),
        ["time"] = new(GenericType.Time),
        ["datetime"] = new(GenericType.DateTime),
        ["timestamp"] = new(GenericType.DateTime),
        ["binary"] = new(GenericType.Binary, Size.Length),
        ["varbinary"] = new(GenericType.Binary, Size.Length),
        ["tinyblob"] = new(GenericType.Binary),
        ["blob"] = new(GenericType.Binary),
        ["mediumblob"] = new(GenericType.Binary),
        ["longblob"] = new(GenericType.Binary),
        ["json"] = new(GenericType.Json),
    };

    // PostgreSQL 沒有獨立的 Unicode 字串型別，字串一律記為 unicode = true
    private static readonly Dictionary<string, Entry> PostgreSql = new()
    {
        ["smallint"] = new(GenericType.SmallInt),
        ["int2"] = new(GenericType.SmallInt),
        ["integer"] = new(GenericType.Int),
        ["int"] = new(GenericType.Int),
        ["int4"] = new(GenericType.Int),
        ["bigint"] = new(GenericType.BigInt),
        ["int8"] = new(GenericType.BigInt),
        ["numeric"] = new(GenericType.Decimal, Size.PrecisionScale),
        ["decimal"] = new(GenericType.Decimal, Size.PrecisionScale),
        ["money"] = new(GenericType.Decimal),
        ["real"] = new(GenericType.Float),
        ["float4"] = new(GenericType.Float),
        ["double precision"] = new(GenericType.Double),
        ["float8"] = new(GenericType.Double),
        ["boolean"] = new(GenericType.Boolean),
        ["bool"] = new(GenericType.Boolean),
        ["character"] = new(GenericType.String, Size.Length, true),
        ["char"] = new(GenericType.String, Size.Length, true),
        ["bpchar"] = new(GenericType.String, Size.Length, true),
        ["character varying"] = new(GenericType.String, Size.Length, true),
        ["varchar"] = new(GenericType.String, Size.Length, true),
        ["text"] = new(GenericType.Text, Unicode: true),
        ["date"] = new(GenericType.Date),
        ["time"] = new(GenericType.Time),
        ["time without time zone"] = new(GenericType.Time),
        ["timestamp"] = new(GenericType.DateTime),
        ["timestamp without time zone"] = new(GenericType.DateTime),
        ["timestamptz"] = new(GenericType.DateTimeOffset),
        ["timestamp with time zone"] = new(GenericType.DateTimeOffset),
        ["bytea"] = new(GenericType.Binary),
        ["uuid"] = new(GenericType.Guid),
        ["json"] = new(GenericType.Json),
        ["jsonb"] = new(GenericType.Json),
        ["xml"] = new(GenericType.Xml),
    };

    private static readonly Dictionary<string, Entry> Oracle = new()
    {
        ["number"] = new(GenericType.Decimal, Size.PrecisionScale),
        ["float"] = new(GenericType.Double),
        ["binary_float"] = new(GenericType.Float),
        ["binary_double"] = new(GenericType.Double),
        ["char"] = new(GenericType.String, Size.Length, false),
        ["varchar2"] = new(GenericType.String, Size.Length, false),
        ["varchar"] = new(GenericType.String, Size.Length, false),
        ["nchar"] = new(GenericType.String, Size.Length, true),
        ["nvarchar2"] = new(GenericType.String, Size.Length, true),
        ["clob"] = new(GenericType.Text, Unicode: false),
        ["long"] = new(GenericType.Text, Unicode: false),
        ["nclob"] = new(GenericType.Text, Unicode: true),
        ["date"] = new(GenericType.DateTime),
        ["timestamp"] = new(GenericType.DateTime),
        ["timestamp with time zone"] = new(GenericType.DateTimeOffset),
        ["timestamp with local time zone"] = new(GenericType.DateTimeOffset),
        ["raw"] = new(GenericType.Binary, Size.Length),
        ["long raw"] = new(GenericType.Binary),
        ["blob"] = new(GenericType.Binary),
        ["xmltype"] = new(GenericType.Xml),
    };
}
