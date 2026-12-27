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

    /// <summary>由工具執行的項目，依清單順序。</summary>
    public IReadOnlyList<ItemSql> AutoItems => Items.Where(i => !i.IsManual).ToList();

    /// <summary>需手動處理的項目，依清單順序；不會執行，也不在 <see cref="Statements"/> 與 <see cref="Preview"/>。</summary>
    public IReadOnlyList<ItemSql> ManualItems => Items.Where(i => i.IsManual).ToList();

    /// <summary>「執行更新」要執行的語句。</summary>
    public IReadOnlyList<SqlStatement> Statements => AutoItems.SelectMany(i => i.Statements).ToList();

    /// <summary>含有不能在交易中執行的語句的項目。</summary>
    public IReadOnlyList<ItemSql> NonTransactionalItems =>
        AutoItems.Where(i => i.Statements.Any(s => !s.CanRunInTransaction)).ToList();

    /// <summary>還原語句寫成可以用該資料庫的工具執行的文字。</summary>
    public string RestoreText(IEnumerable<string> statements) =>
        _generator.Script(statements.Select(s => new SqlStatement(s)));

    /// <summary>由工具執行的項目每個一段，段首以註解寫出項目。</summary>
    public string Preview => string.Join("\n", AutoItems.Select(Section));

    /// <summary>
    /// 由工具執行的項目：<paramref name="single"/> 時集中在一個檔案 <paramref name="fileName"/>；否則一個項目一個檔案，
    /// 檔名以清單順序為前綴，例如 <c>001_Table_dbo.Customer_Column_Email.sql</c>。
    /// </summary>
    public IReadOnlyList<SqlFile> Files(bool single, string fileName) =>
        AutoItems.Count == 0 ? []
        : single ? [new SqlFile(fileName, Preview)]
        : Numbered(AutoItems);

    /// <summary>需手動處理的項目：一律一個項目一個檔案，從 001 編號。</summary>
    public IReadOnlyList<SqlFile> ManualFiles => Numbered(ManualItems);

    private List<SqlFile> Numbered(IReadOnlyList<ItemSql> items) =>
        items.Select((item, i) => new SqlFile($"{i + 1:000}_{Slug(item.Difference)}.sql", Section(item))).ToList();

    /// <summary>一個項目的 SQL；需手動處理的項目第一行寫出原因，接著是註解與可以執行的語句。</summary>
    public string Section(ItemSql item)
    {
        if (item.IsManual)
        {
            return $"-- 需手動處理：{item.Difference.ManualReason}\n"
                + string.Concat(item.Comments.Select(c => $"-- {c}\n"))
                + _generator.Script(item.Statements);
        }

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

    /// <summary><c>物件類型_物件[_項目類型_項目[_屬性]]</c>；屬性只用於拆成兩項的 column。</summary>
    private static string Slug(SchemaDifference d)
    {
        var name = $"{d.ObjectKind}_{d.ObjectName}";
        if (d.ChildKind is { } child and not SchemaChildKind.Definition)
        {
            name += $"_{child}_{d.ChildName}";
        }

        name += d.Part switch
        {
            null => "",
            ColumnPart.Identity => "_IDENTITY",
            var part => $"_{part}",
        };
        return Unsafe().Replace(name, "_");
    }

    [GeneratedRegex(@"[^\w.]+")]
    private static partial Regex Unsafe();
}

/// <summary>警告的一條原因；<see cref="IsSevere"/> 以紅色顯示。</summary>
public sealed record CollectionWarning(string Text, bool IsSevere = false);

/// <summary>警告區塊中一個物件的原因；有紅色原因時整個區塊為紅色。</summary>
public sealed record CollectionWarningGroup(string ObjectName, IReadOnlyList<CollectionWarning> Reasons)
{
    public bool IsSevere => Reasons.Any(r => r.IsSevere);
}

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
    /// 警告區塊：只看收集清單中的項目，依清單順序一個物件一組，逐條列出原因（sequence 的起始號碼、重建 Type 的影響、時間精度、
    /// DROP 語句、不能在交易中執行）；原因屬於子項時，子項名稱寫在原因前面。沒有警告時為空。
    /// </summary>
    public static IReadOnlyList<CollectionWarningGroup> Warnings(IEnumerable<ItemSql> items)
    {
        var groups = new List<(string Name, List<CollectionWarning> Reasons)>();
        foreach (var item in items)
        {
            var reasons = Reasons(item);
            if (reasons.Count == 0)
            {
                continue;
            }

            var name = item.Difference.ObjectName;
            var index = groups.FindIndex(g => g.Name == name);
            if (index < 0)
            {
                groups.Add((name, []));
                index = groups.Count - 1;
            }

            groups[index].Reasons.AddRange(reasons);
        }

        return groups.Select(g => new CollectionWarningGroup(g.Name, g.Reasons)).ToList();
    }

    /// <summary>修改 Type 時的警告：後面接會一併重建的物件名稱。</summary>
    public const string RebuiltWithType = "會一併重建：";

    /// <summary>修改 Type、但目標是從 YAML 讀取時的警告。</summary>
    public const string UnknownTypeUsers = "未確認哪些物件使用這個 Type";

    /// <summary>建立語句沒有 <c>START WITH</c>：遞增的從最小值開始，遞減的從最大值開始。</summary>
    private static string? SequenceStart(string definition)
    {
        var limit = Regex.IsMatch(definition, @"\bINCREMENT BY -") ? "MAXVALUE" : "MINVALUE";
        return Regex.Match(definition, $@"\b{limit} (-?\d+)") is { Success: true } m ? m.Groups[1].Value : null;
    }

    private static List<CollectionWarning> Reasons(ItemSql item)
    {
        var d = item.Difference;
        var prefix = d.ChildKind is null or SchemaChildKind.Definition ? "" : $"{d.ChildName}：";
        var reasons = new List<CollectionWarning>();
        if (d is { ObjectKind: SchemaObjectKind.Sequence, Kind: DifferenceKind.Added } && SequenceStart(d.BaseText!) is { } start)
        {
            reasons.Add(new($"sequence 從 {start} 開始，目標已有資料時請先調整"));
        }

        reasons.AddRange(item.Warnings
            .Where(w => w.StartsWith(RebuiltWithType, StringComparison.Ordinal) || w == UnknownTypeUsers)
            .Select(w => new CollectionWarning(w)));

        if (item.Warnings.Any(w => w.Contains("時間精度")))
        {
            reasons.Add(new($"{prefix}時間精度可能改變"));
        }

        if (d.Kind == DifferenceKind.Removed)
        {
            reasons.Add(new($"{prefix}包含 DROP 語句", true));
        }

        if (item.Statements.Any(s => !s.CanRunInTransaction))
        {
            reasons.Add(new(
                $"{prefix}不能在交易中執行，無法「執行更新」到 SQL Server / PostgreSQL，請移出清單後改用「產生 SQL 檔案」", true));
        }

        return reasons;
    }
}
