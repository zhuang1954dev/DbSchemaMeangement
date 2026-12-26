using DbSchemaManager.Domain.Schema;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.EventEmitters;
using YamlDotNet.Serialization.NamingConventions;

namespace DbSchemaManager.Infrastructure.Files.Schemas;

/// <summary>YAML 資料夾的序列化設定與 Domain ↔ DTO 對應。</summary>
internal static class SchemaYaml
{
    internal static readonly ISerializer Serializer = new SerializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull | DefaultValuesHandling.OmitEmptyCollections)
        .WithEventEmitter(next => new MultilineLiteralEmitter(next))
        .Build();

    internal static readonly IDeserializer Deserializer = new DeserializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .Build();

    internal static string CamelCase<T>(T value) where T : struct, Enum
    {
        var text = value.ToString();
        return char.ToLowerInvariant(text[0]) + text[1..];
    }

    /// <summary>預設值不寫進檔案。</summary>
    private static string? Optional<T>(T value) where T : struct, Enum =>
        value.Equals(default(T)) ? null : CamelCase(value);

    private static bool? Optional(bool value) => value ? true : null;

    private static T Parse<T>(string? text) where T : struct, Enum =>
        text is null ? default : Enum.Parse<T>(text, ignoreCase: true);

    internal static TableDto ToDto(Table table) => new()
    {
        Name = table.Name,
        Columns = table.Columns.Select(c => new ColumnDto
        {
            Name = c.Name,
            DbType = c.DataType.DbType,
            Type = CamelCase(c.DataType.Type),
            Length = c.DataType.Length,
            Precision = c.DataType.Precision,
            Scale = c.DataType.Scale,
            Unicode = c.DataType.Unicode,
            Nullable = c.IsNullable,
            Description = c.Description,
            Identity = c.Identity is { } i
                ? new IdentityDto { Seed = i.Seed, Increment = i.Increment, Generation = Optional(i.Generation) }
                : null,
            Computed = c.Computed is { } e
                ? new ComputedDto { Expression = e.Expression, Persisted = Optional(e.IsPersisted) }
                : null,
        }).ToList(),
        PrimaryKey = table.PrimaryKey is null
            ? null
            : new PrimaryKeyDto
            {
                Name = table.PrimaryKey.Name,
                Columns = [.. table.PrimaryKey.Columns],
                NonClustered = Optional(table.PrimaryKey.IsNonClustered),
            },
        Indexes = table.Indexes.Select(i => new IndexDto
        {
            Name = i.Name,
            Columns = [.. i.Columns],
            Unique = i.IsUnique,
            Descending = i.DescendingColumns.Count == 0 ? null : [.. i.DescendingColumns],
            Clustered = Optional(i.IsClustered),
            Include = i.IncludedColumns.Count == 0 ? null : [.. i.IncludedColumns],
            Filter = i.Filter,
        }).ToList(),
        ForeignKeys = table.ForeignKeys.Select(f => new ForeignKeyDto
        {
            Name = f.Name,
            Columns = [.. f.Columns],
            ReferencedTable = f.ReferencedTable,
            ReferencedColumns = [.. f.ReferencedColumns],
            OnDelete = Optional(f.OnDelete),
            OnUpdate = Optional(f.OnUpdate),
        }).ToList(),
        Constraints = table.Constraints.Select(c => new ConstraintDto
        {
            Name = c.Name,
            Kind = CamelCase(c.Kind),
            Columns = [.. c.Columns],
            Expression = c.Expression,
        }).ToList(),
    };

    internal static Table FromDto(TableDto dto) => new(
        dto.Name,
        dto.Columns.Select(c => new Column(
            c.Name,
            new ColumnType(
                c.DbType,
                Enum.Parse<GenericType>(c.Type, ignoreCase: true),
                c.Length,
                c.Precision,
                c.Scale,
                c.Unicode),
            c.Nullable,
            string.IsNullOrEmpty(c.Description) ? null : c.Description,
            c.Identity is { } i ? new Identity(i.Seed, i.Increment, Parse<IdentityGeneration>(i.Generation)) : null,
            c.Computed is { } e ? new ComputedColumn(e.Expression, e.Persisted ?? false) : null)).ToList(),
        dto.PrimaryKey is null
            ? null
            : new PrimaryKey(dto.PrimaryKey.Name, dto.PrimaryKey.Columns, dto.PrimaryKey.NonClustered ?? false),
        dto.Indexes.Select(i => new TableIndex(
            i.Name, i.Columns, i.Unique, i.Descending, i.Clustered ?? false, i.Filter, i.Include)).ToList(),
        dto.ForeignKeys.Select(f => new ForeignKey(
            f.Name, f.Columns, f.ReferencedTable, f.ReferencedColumns,
            Parse<ReferentialAction>(f.OnDelete), Parse<ReferentialAction>(f.OnUpdate))).ToList(),
        dto.Constraints.Select(c => new TableConstraint(
            c.Name,
            Enum.Parse<ConstraintKind>(c.Kind, ignoreCase: true),
            c.Columns,
            c.Expression)).ToList());

    internal static DefinitionDto ToDto(string name, string definition) => new() { Name = name, Definition = definition };

    /// <summary>多行文字用 literal block（|）輸出，讓定義語法在檔案裡保持原本的換行與縮排。</summary>
    private sealed class MultilineLiteralEmitter(IEventEmitter next) : ChainedEventEmitter(next)
    {
        public override void Emit(ScalarEventInfo eventInfo, IEmitter emitter)
        {
            if (eventInfo.Source.Value is string text)
            {
                if (CanUseLiteral(text))
                {
                    eventInfo.Style = ScalarStyle.Literal;
                }
                else if (text.Contains('\r'))
                {
                    eventInfo.Style = ScalarStyle.DoubleQuoted;
                }
            }

            base.Emit(eventInfo, emitter);
        }

        // 含 \r 或行尾空白的文字用 literal block 無法原樣還原，\r 改用雙引號格式（以跳脫字元保存），行尾空白交給預設格式處理
        private static bool CanUseLiteral(string text) =>
            text.Contains('\n') && !text.Contains('\r') && text.Split('\n').All(l => l.Length == 0 || (l[^1] != ' ' && l[^1] != '\t'));
    }
}
