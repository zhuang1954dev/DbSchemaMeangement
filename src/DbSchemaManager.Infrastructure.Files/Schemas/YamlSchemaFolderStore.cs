using System.Text;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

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
    private const string PackagesDir = "packages";
    private const string SequencesDir = "sequences";

    public void Write(string folder, DatabaseSchema schema)
    {
        if (CaseConflicts.Find(schema) is [var conflict, ..])
        {
            throw new InvalidOperationException($"名稱只差大小寫的物件只能保留一個：{string.Join("、", conflict.Names)}");
        }

        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, DatabaseFile), SchemaYaml.Serializer.Serialize(new DatabaseDto { DbKind = SchemaYaml.CamelCase(schema.Kind) }));

        WriteObjects(folder, TablesDir, schema.Tables.Select(t => (t.Name, (object)SchemaYaml.ToDto(t))));
        WriteObjects(folder, ViewsDir, schema.Views.Select(o => (o.Name, (object)SchemaYaml.ToDto(o.Name, o.Definition))));
        WriteObjects(folder, ProceduresDir, schema.Procedures.Select(o => (o.Name, (object)SchemaYaml.ToDto(o.Name, o.Definition))));
        WriteObjects(folder, FunctionsDir, schema.Functions.Select(o => (o.Name, (object)SchemaYaml.ToDto(o.Name, o.Definition))));
        WriteObjects(folder, TriggersDir, schema.Triggers.Select(o => (o.Name, (object)SchemaYaml.ToDto(o.Name, o.Definition))));
        WriteObjects(folder, TypesDir, schema.Types.Select(o => (o.Name, (object)SchemaYaml.ToDto(o.Name, o.Definition))));
        WriteObjects(folder, PackagesDir, schema.Packages.Select(o => (o.Name, (object)SchemaYaml.ToDto(o.Name, o.Definition))));
        WriteObjects(folder, SequencesDir, schema.Sequences.Select(o => (o.Name, (object)SchemaYaml.ToDto(o.Name, o.Definition))));
    }

    public DatabaseSchema? Read(string folder)
    {
        var databaseFile = Path.Combine(folder, DatabaseFile);
        if (!File.Exists(databaseFile))
        {
            return null;
        }

        var database = SchemaYaml.Deserializer.Deserialize<DatabaseDto>(File.ReadAllText(databaseFile));
        var kind = Enum.Parse<DatabaseKind>(database.DbKind, ignoreCase: true);

        return new DatabaseSchema(
            kind,
            Tables: ReadObjects<TableDto>(folder, TablesDir).Select(SchemaYaml.FromDto).ToList(),
            Views: ReadObjects<DefinitionDto>(folder, ViewsDir).Select(d => new View(d.Name, d.Definition)).ToList(),
            Procedures: ReadObjects<DefinitionDto>(folder, ProceduresDir).Select(d => new StoredProcedure(d.Name, d.Definition)).ToList(),
            Functions: ReadObjects<DefinitionDto>(folder, FunctionsDir).Select(d => new Function(d.Name, d.Definition)).ToList(),
            Triggers: ReadObjects<DefinitionDto>(folder, TriggersDir).Select(d => new Trigger(d.Name, d.Definition)).ToList(),
            Types: ReadObjects<DefinitionDto>(folder, TypesDir).Select(d => new UserType(d.Name, d.Definition)).ToList(),
            Packages: ReadObjects<DefinitionDto>(folder, PackagesDir).Select(d => new Package(d.Name, d.Definition)).ToList(),
            Sequences: ReadObjects<DefinitionDto>(folder, SequencesDir).Select(d => new Sequence(d.Name, d.Definition)).ToList());
    }

    public string RelativePath(SchemaObjectKind kind, string name)
    {
        var dir = kind switch
        {
            SchemaObjectKind.Table => TablesDir,
            SchemaObjectKind.View => ViewsDir,
            SchemaObjectKind.Procedure => ProceduresDir,
            SchemaObjectKind.Function => FunctionsDir,
            SchemaObjectKind.Trigger => TriggersDir,
            SchemaObjectKind.Package => PackagesDir,
            SchemaObjectKind.Sequence => SequencesDir,
            _ => TypesDir,
        };
        return $"{dir}/{EncodeFileName(name)}.yaml";
    }

    private static void WriteObjects(string folder, string dirName, IEnumerable<(string Name, object Dto)> objects)
    {
        var dir = Path.Combine(folder, dirName);
        // 區分大小寫：物件名稱只改大小寫時，先刪除舊檔名的檔案再寫入
        var wanted = new Dictionary<string, object>(StringComparer.Ordinal);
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
            File.WriteAllText(Path.Combine(dir, fileName), SchemaYaml.Serializer.Serialize(dto));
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
            .Select(f => SchemaYaml.Deserializer.Deserialize<T>(File.ReadAllText(f)))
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
}
