using System.Text;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Schema;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.EventEmitters;
using YamlDotNet.Serialization.NamingConventions;

namespace DbSchemaManager.Infrastructure.Files.Schemas;

public sealed class YamlSchemaFolderStore : ISchemaFolderStore
{
    private const string DatabaseFile = "database.yaml";
    private const string TablesDir = "tables";
    private const string ViewsDir = "views";
    private const string ProceduresDir = "procedures";
    private const string FunctionsDir = "functions";
    private const string TriggersDir = "triggers";
    private const string TypesDir = "types";

    private static readonly ISerializer Serializer = new SerializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull | DefaultValuesHandling.OmitEmptyCollections)
        .WithEventEmitter(next => new MultilineLiteralEmitter(next))
        .Build();

    private static readonly IDeserializer Deserializer = new DeserializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .Build();

    public void Write(string folder, DatabaseSchema schema)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, DatabaseFile), Serializer.Serialize(new DatabaseDto { DbKind = CamelCase(schema.Kind) }));

        WriteObjects(folder, TablesDir, schema.Tables.Select(t => (t.Name, (object)ToDto(t))));
        WriteObjects(folder, ViewsDir, schema.Views.Select(o => (o.Name, (object)ToDto(o.Name, o.Definition))));
        WriteObjects(folder, ProceduresDir, schema.Procedures.Select(o => (o.Name, (object)ToDto(o.Name, o.Definition))));
        WriteObjects(folder, FunctionsDir, schema.Functions.Select(o => (o.Name, (object)ToDto(o.Name, o.Definition))));
        WriteObjects(folder, TriggersDir, schema.Triggers.Select(o => (o.Name, (object)ToDto(o.Name, o.Definition))));
        WriteObjects(folder, TypesDir, schema.Types.Select(o => (o.Name, (object)ToDto(o.Name, o.Definition))));
    }

    public DatabaseSchema? Read(string folder)
    {
        var databaseFile = Path.Combine(folder, DatabaseFile);
        if (!File.Exists(databaseFile))
        {
            return null;
        }

        var database = Deserializer.Deserialize<DatabaseDto>(File.ReadAllText(databaseFile));
        var kind = Enum.Parse<DatabaseKind>(database.DbKind, ignoreCase: true);

        return new DatabaseSchema(
            kind,
            Tables: ReadObjects<TableDto>(folder, TablesDir).Select(FromDto).ToList(),
            Views: ReadObjects<DefinitionDto>(folder, ViewsDir).Select(d => new View(d.Name, d.Definition)).ToList(),
            Procedures: ReadObjects<DefinitionDto>(folder, ProceduresDir).Select(d => new StoredProcedure(d.Name, d.Definition)).ToList(),
            Functions: ReadObjects<DefinitionDto>(folder, FunctionsDir).Select(d => new Function(d.Name, d.Definition)).ToList(),
            Triggers: ReadObjects<DefinitionDto>(folder, TriggersDir).Select(d => new Trigger(d.Name, d.Definition)).ToList(),
            Types: ReadObjects<DefinitionDto>(folder, TypesDir).Select(d => new UserType(d.Name, d.Definition)).ToList());
    }

    private static void WriteObjects(string folder, string dirName, IEnumerable<(string Name, object Dto)> objects)
    {
        var dir = Path.Combine(folder, dirName);
        var wanted = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, dto) in objects)
        {
            wanted[EncodeFileName(name) + ".yaml"] = dto;
        }

        if (Directory.Exists(dir))
        {
            foreach (var file in Directory.EnumerateFiles(dir, "*.yaml"))
            {
                if (!wanted.ContainsKey(Path.GetFileName(file)))
                {
                    File.Delete(file);
                }
            }
        }

        if (wanted.Count == 0)
        {
            if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
            {
                Directory.Delete(dir);
            }

            return;
        }

        Directory.CreateDirectory(dir);
        foreach (var (fileName, dto) in wanted)
        {
            File.WriteAllText(Path.Combine(dir, fileName), Serializer.Serialize(dto));
        }
    }

    private static IEnumerable<T> ReadObjects<T>(string folder, string dirName)
    {
        var dir = Path.Combine(folder, dirName);
        if (!Directory.Exists(dir))
        {
            return [];
        }

        return Directory.EnumerateFiles(dir, "*.yaml")
            .OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => Deserializer.Deserialize<T>(File.ReadAllText(f)))
            .ToList();
    }

    /// <summary>把檔名不能用的字元與 % 編成 %XX，確保不同的物件名稱對應不同的檔名。</summary>
    private static string EncodeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder();
        foreach (var ch in name)
        {
            if (ch == '%' || Array.IndexOf(invalid, ch) >= 0)
            {
                sb.Append('%').Append(((int)ch).ToString("X2"));
            }
            else
            {
                sb.Append(ch);
            }
        }

        return sb.ToString();
    }

    private static string CamelCase<T>(T value) where T : struct, Enum
    {
        var text = value.ToString();
        return char.ToLowerInvariant(text[0]) + text[1..];
    }

    private static TableDto ToDto(Table table) => new()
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
        }).ToList(),
        PrimaryKey = table.PrimaryKey is null
            ? null
            : new PrimaryKeyDto { Name = table.PrimaryKey.Name, Columns = [.. table.PrimaryKey.Columns] },
        Indexes = table.Indexes.Select(i => new IndexDto { Name = i.Name, Columns = [.. i.Columns], Unique = i.IsUnique }).ToList(),
        ForeignKeys = table.ForeignKeys.Select(f => new ForeignKeyDto
        {
            Name = f.Name,
            Columns = [.. f.Columns],
            ReferencedTable = f.ReferencedTable,
            ReferencedColumns = [.. f.ReferencedColumns],
        }).ToList(),
        Constraints = table.Constraints.Select(c => new ConstraintDto
        {
            Name = c.Name,
            Kind = CamelCase(c.Kind),
            Columns = [.. c.Columns],
            Expression = c.Expression,
        }).ToList(),
    };

    private static Table FromDto(TableDto dto) => new(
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
            c.Nullable)).ToList(),
        dto.PrimaryKey is null ? null : new PrimaryKey(dto.PrimaryKey.Name, dto.PrimaryKey.Columns),
        dto.Indexes.Select(i => new TableIndex(i.Name, i.Columns, i.Unique)).ToList(),
        dto.ForeignKeys.Select(f => new ForeignKey(f.Name, f.Columns, f.ReferencedTable, f.ReferencedColumns)).ToList(),
        dto.Constraints.Select(c => new TableConstraint(
            c.Name,
            Enum.Parse<ConstraintKind>(c.Kind, ignoreCase: true),
            c.Columns,
            c.Expression)).ToList());

    private static DefinitionDto ToDto(string name, string definition) => new() { Name = name, Definition = definition };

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
