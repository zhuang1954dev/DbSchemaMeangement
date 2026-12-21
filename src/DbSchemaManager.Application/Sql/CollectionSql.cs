using System.Text;
using System.Text.RegularExpressions;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;

namespace DbSchemaManager.Application.Sql;

/// <summary>一個要寫出的 SQL 檔案；<see cref="Name"/> 不含資料夾。</summary>
public sealed record SqlFile(string Name, string Content);

/// <summary>寫出 SQL 檔案；資料夾不存在時建立。</summary>
public interface ISqlFileWriter
{
    void Write(string path, string content);
}

/// <summary>收集清單依清單順序產生的 SQL。</summary>
public sealed partial class CollectionSql
{
    private readonly ISqlGenerator _generator;

    internal CollectionSql(ISqlGenerator generator, IReadOnlyList<ItemSql> items)
    {
        _generator = generator;
        Items = items;
    }

    public DatabaseKind Kind => _generator.Kind;

    public IReadOnlyList<ItemSql> Items { get; }

    public IReadOnlyList<SqlStatement> Statements => Items.SelectMany(i => i.Statements).ToList();

    /// <summary>有欄位換算時間型別（跨 DB）：時間精度可能改變。</summary>
    public bool ChangesTimePrecision => Items.Any(i => i.Warnings.Any(w => w.Contains("時間精度")));

    /// <summary>含有不能在交易中執行的語句的項目。</summary>
    public IReadOnlyList<ItemSql> NonTransactionalItems =>
        Items.Where(i => i.Statements.Any(s => !s.CanRunInTransaction)).ToList();

    /// <summary>還原語句寫成可以用該資料庫的工具執行的文字。</summary>
    public string RestoreText(IEnumerable<string> statements) =>
        _generator.Script(statements.Select(s => new SqlStatement(s)));

    /// <summary>SQL 預覽：每個項目一段，段首以註解寫出項目。</summary>
    public string Preview => string.Join("\n", Items.Select(Section));

    /// <summary>
    /// <paramref name="single"/> 時集中在一個檔案 <paramref name="fileName"/>；否則一個項目一個檔案，
    /// 檔名以清單順序為前綴，例如 <c>001_dbo.Customer_Email.sql</c>。
    /// </summary>
    public IReadOnlyList<SqlFile> Files(bool single, string fileName) => single
        ? [new SqlFile(fileName, Preview)]
        : Items.Select((item, i) => new SqlFile($"{i + 1:000}_{Slug(item.Difference)}.sql", Section(item))).ToList();

    private string Section(ItemSql item)
    {
        var sb = new StringBuilder($"-- {Label(item.Difference)}\n");
        if (item.Statements.Count == 0 && item.Note is not null)
        {
            sb.Append($"-- {item.Note}\n");
        }

        sb.Append(_generator.Script(item.Statements));
        return sb.ToString();
    }

    /// <summary>子項為 <c>dbo.Customer.Email</c>；整個 table 與程式物件只寫物件名稱，例如 <c>dbo.OrderHistory</c>。</summary>
    public static string Label(SchemaDifference d) =>
        d.ChildKind is null or SchemaChildKind.Definition ? d.ObjectName : $"{d.ObjectName}.{d.ChildName}";

    private static string Slug(SchemaDifference d)
    {
        var name = d.ChildKind is null or SchemaChildKind.Definition ? d.ObjectName : $"{d.ObjectName}_{d.ChildName}";
        return Unsafe().Replace(name, "_");
    }

    [GeneratedRegex(@"[^\w.]+")]
    private static partial Regex Unsafe();
}

/// <summary>警告區塊的一則；<see cref="IsSevere"/> 以紅色顯示。</summary>
public sealed record CollectionWarning(string Text, bool IsSevere = false);

/// <summary>產生、存檔與執行收集清單的 SQL。</summary>
public sealed class CollectionSqlService(
    IEnumerable<ISqlGenerator> generators,
    IEnumerable<ITransactionalSqlExecutor> transactional,
    IEnumerable<IRestorableSqlExecutor> restorable,
    ISqlFileWriter files)
{
    private readonly Dictionary<DatabaseKind, ISqlGenerator> _generators = generators.ToDictionary(g => g.Kind);
    private readonly Dictionary<DatabaseKind, ITransactionalSqlExecutor> _transactional = transactional.ToDictionary(e => e.Kind);
    private readonly Dictionary<DatabaseKind, IRestorableSqlExecutor> _restorable = restorable.ToDictionary(e => e.Kind);

    /// <summary>可以產生 SQL 的資料庫種類，依 <see cref="DatabaseKind"/> 的順序。</summary>
    public IReadOnlyList<DatabaseKind> GeneratorKinds => _generators.Keys.Order().ToList();

    public bool CanGenerate(DatabaseKind kind) => _generators.ContainsKey(kind);

    public bool CanExecute(DatabaseKind kind) => _transactional.ContainsKey(kind) || _restorable.ContainsKey(kind);

    /// <summary>SQL Server、PostgreSQL 以交易執行；MySQL/MariaDB、Oracle 以還原腳本代替（ADR 0002）。</summary>
    public bool UsesTransaction(DatabaseKind kind) => _transactional.ContainsKey(kind);

    public CollectionSql Generate(DatabaseKind kind, IReadOnlyList<SchemaDifference> items, CompareResult compare)
    {
        var generator = _generators[kind];
        var baseSchema = compare.BaseSchema ?? new Domain.Schema.DatabaseSchema(compare.BaseKind);
        var targetSchema = compare.TargetSchema ?? new Domain.Schema.DatabaseSchema(compare.TargetKind);
        return new CollectionSql(generator, generator.Generate(items, baseSchema, targetSchema));
    }

    /// <summary>寫出檔案，回傳寫出的完整路徑。</summary>
    public IReadOnlyList<string> Save(IReadOnlyList<SqlFile> sqlFiles, string folder)
    {
        var paths = new List<string>();
        foreach (var file in sqlFiles)
        {
            var path = Path.Combine(folder, file.Name);
            files.Write(path, file.Content);
            paths.Add(path);
        }

        return paths;
    }

    public Task<ITransactionRun> ExecuteInTransactionAsync(
        ConnectionSettings connection, string password, IReadOnlyList<SqlStatement> statements, CancellationToken cancellationToken) =>
        _transactional[connection.Kind].ExecuteAsync(connection, password, statements, cancellationToken);

    public Task<IRestorableRun> ExecuteWithRestoreAsync(
        ConnectionSettings connection, string password, IReadOnlyList<SqlStatement> statements, CancellationToken cancellationToken) =>
        _restorable[connection.Kind].ExecuteAsync(connection, password, statements, cancellationToken);

    /// <summary>
    /// 警告區塊：時間精度、DROP 語句、不能在交易中執行的語句、未收集的項目與原因；沒有警告時為空。
    /// </summary>
    public static IReadOnlyList<CollectionWarning> Warnings(CollectionSql sql, IEnumerable<DiffItem> allItems)
    {
        var warnings = new List<CollectionWarning>();
        if (sql.ChangesTimePrecision)
        {
            warnings.Add(new("注意：時間精度可能改變。請確認基準與目標資料庫的時間型別精度。"));
        }

        var drops = sql.Items.Where(i => i.Difference.Kind == DifferenceKind.Removed).Select(i => CollectionSql.Label(i.Difference)).ToList();
        if (drops.Count > 0)
        {
            warnings.Add(new($"包含 DROP 語句：{string.Join("、", drops)}。", true));
        }

        var noTx = sql.NonTransactionalItems.Select(i => CollectionSql.Label(i.Difference)).ToList();
        if (noTx.Count > 0)
        {
            warnings.Add(new(
                "以下項目不能在交易中執行，清單含有這些項目時無法「執行更新」到 SQL Server / PostgreSQL，" +
                $"請移出清單後改用「產生 SQL 檔案」手動執行：{string.Join("、", noTx)}。", true));
        }

        var blocked = allItems.Where(i => i.IsBlocked).ToList();
        var drop = blocked.Where(i => i.Difference.Restriction == DifferenceRestriction.UnsupportedDrop).ToList();
        if (drop.Count > 0)
        {
            warnings.Add(new(
                $"有 {drop.Count} 個刪除 table 或 column 的差異未收集（不支援 DROP TABLE / TRUNCATE TABLE / DROP COLUMN）：" +
                $"{string.Join("、", drop.Select(i => CollectionSql.Label(i.Difference)))}。"));
        }

        var manual = blocked.Where(i => i.Difference.Restriction == DifferenceRestriction.ManualHandling).ToList();
        if (manual.Count > 0)
        {
            warnings.Add(new(
                $"有 {manual.Count} 個需手動處理的項目未收集：{string.Join("、", manual.Select(i => CollectionSql.Label(i.Difference)))}。"));
        }

        return warnings;
    }
}
