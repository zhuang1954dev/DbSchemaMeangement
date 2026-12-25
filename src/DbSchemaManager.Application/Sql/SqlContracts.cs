using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Sql;

/// <summary>
/// 一條 SQL 語句；<see cref="CanRunInTransaction"/> 為 false 時不能在交易中執行（例如 SQL Server 的全文檢索索引）。
/// <see cref="Restore"/> 是撤銷這條語句的還原語句，依執行前目標的結構產生（MySQL/MariaDB、Oracle 用，ADR 0002）。
/// </summary>
public sealed record SqlStatement(string Text, bool CanRunInTransaction = true, IReadOnlyList<string>? Restore = null)
{
    public IReadOnlyList<string> Restore { get; init; } = Restore ?? [];
}

/// <summary>
/// 一個收集項目產生的語句。<see cref="Statements"/> 為空時，<see cref="Note"/> 說明原因
/// （例如 default constraint 已併入同一批新增欄位的語句）。<see cref="Warnings"/> 例如「時間精度可能改變」。
/// <see cref="Comments"/> 是需手動處理的項目寫在語句前面的註解：操作步驟、要確認後才執行的語句、不能換算的設定。
/// </summary>
public sealed record ItemSql(
    SchemaDifference Difference,
    IReadOnlyList<SqlStatement> Statements,
    IReadOnlyList<string> Warnings,
    string? Note = null,
    IReadOnlyList<string>? Comments = null)
{
    public IReadOnlyList<string> Comments { get; init; } = Comments ?? [];

    /// <summary>「執行更新」不執行這個項目（ADR 0008）。</summary>
    public bool IsManual => Difference.ManualReason is not null;
}

/// <summary>產生把目標更新成基準的 SQL；每種資料庫一個實作，輸出該資料庫的語法。</summary>
public interface ISqlGenerator
{
    DatabaseKind Kind { get; }

    /// <summary>
    /// 依 <paramref name="items"/> 的順序產生語句。<paramref name="baseSchema"/> 的種類可以和 <see cref="Kind"/> 不同
    /// （YAML 對 YAML 跨 DB 比對後產生 SQL 檔案）：table 依通用型別換算，程式物件照原始定義輸出。
    /// </summary>
    /// <exception cref="InvalidOperationException">項目是刪除 table、column、sequence，或型別無法轉換。</exception>
    IReadOnlyList<ItemSql> Generate(
        IReadOnlyList<SchemaDifference> items, DatabaseSchema baseSchema, DatabaseSchema targetSchema);

    /// <summary>
    /// 把語句寫成可以用該資料庫的工具執行的文字（例如 SQL Server 以 <c>GO</c> 分隔，Oracle 的 PL/SQL 以 <c>/</c> 結尾）。
    /// </summary>
    string Script(IEnumerable<SqlStatement> statements);
}

public enum StatementStatus
{
    Succeeded,
    Failed,
    NotRun,
    RolledBack,
    Restored,
}

public sealed record StatementResult(string Text, StatementStatus Status, string? Error = null);

/// <summary>
/// 交易中執行的結果。全部成功時已經 commit；有語句失敗時交易還沒結束，由呼叫端選擇
/// <see cref="RollbackAsync"/>（全部復原）或 <see cref="CommitAsync"/>（保留已成功的語句）。
/// </summary>
public interface ITransactionRun : IAsyncDisposable
{
    IReadOnlyList<StatementResult> Results { get; }

    bool HasFailed { get; }

    /// <summary>失敗後交易仍可 commit；資料庫已把交易標成只能 Rollback 時為 false。</summary>
    bool CanCommit { get; }

    /// <summary>交易已結束（已 commit 或已 Rollback）。</summary>
    bool IsCompleted { get; }

    Task CommitAsync(CancellationToken cancellationToken);

    Task RollbackAsync(CancellationToken cancellationToken);
}

/// <summary>SQL Server、PostgreSQL：所有語句在同一個交易中依序執行，遇到失敗就停止，後面的語句不執行。</summary>
public interface ITransactionalSqlExecutor
{
    DatabaseKind Kind { get; }

    /// <exception cref="NonTransactionalStatementException">有不能在交易中執行的語句。</exception>
    Task<ITransactionRun> ExecuteAsync(
        ConnectionSettings connection,
        string password,
        IReadOnlyList<SqlStatement> statements,
        CancellationToken cancellationToken);
}

/// <summary>
/// MySQL/MariaDB、Oracle 的執行結果：DDL 會自動 commit，失敗時由呼叫端選擇 <see cref="RestoreAsync"/>
/// （依相反順序執行已成功語句的還原語句）或 <see cref="Keep"/>（保留已執行的結果）。
/// </summary>
public interface IRestorableRun : IAsyncDisposable
{
    IReadOnlyList<StatementResult> Results { get; }

    /// <summary>還原語句的執行結果，依執行順序。</summary>
    IReadOnlyList<StatementResult> RestoreResults { get; }

    bool HasFailed { get; }

    /// <summary>已全部成功，或失敗後已選擇還原或保留。</summary>
    bool IsCompleted { get; }

    Task RestoreAsync(CancellationToken cancellationToken);

    void Keep();
}

/// <summary>MySQL/MariaDB、Oracle：語句依序執行，遇到失敗就停止，後面的語句不執行。</summary>
public interface IRestorableSqlExecutor
{
    DatabaseKind Kind { get; }

    Task<IRestorableRun> ExecuteAsync(
        ConnectionSettings connection,
        string password,
        IReadOnlyList<SqlStatement> statements,
        CancellationToken cancellationToken);
}

public static class RestoreScript
{
    /// <summary>
    /// 失敗時要執行的還原語句：已成功的語句依相反順序撤銷。失敗的語句若是 <c>CREATE OR REPLACE</c>
    /// （程式物件編譯失敗仍會被取代）也一併還原。
    /// </summary>
    public static IReadOnlyList<string> For(IReadOnlyList<SqlStatement> statements, IReadOnlyList<StatementResult> results) =>
        statements
            .Select((s, i) => (Statement: s, Status: i < results.Count ? results[i].Status : StatementStatus.NotRun))
            .Where(x => x.Status == StatementStatus.Succeeded
                || x.Status == StatementStatus.Failed && IsCreateOrReplace(x.Statement.Text))
            .Reverse()
            .SelectMany(x => x.Statement.Restore)
            .ToList();

    /// <summary>執行前的預覽：假設全部語句都已執行，依相反順序列出所有還原語句。</summary>
    public static IReadOnlyList<string> Preview(IReadOnlyList<SqlStatement> statements) =>
        statements.Reverse().SelectMany(s => s.Restore).ToList();

    private static bool IsCreateOrReplace(string text) =>
        text.TrimStart().StartsWith("CREATE OR REPLACE", StringComparison.OrdinalIgnoreCase);
}

public sealed class NonTransactionalStatementException(string statement)
    : InvalidOperationException($"不能在交易中執行的語句：{statement}")
{
    public string Statement { get; } = statement;
}
