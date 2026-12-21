using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Sql;

/// <summary>一條 SQL 語句；<see cref="CanRunInTransaction"/> 為 false 時不能在交易中執行（例如 SQL Server 的全文檢索索引）。</summary>
public sealed record SqlStatement(string Text, bool CanRunInTransaction = true);

/// <summary>
/// 一個收集項目產生的語句。<see cref="Statements"/> 為空時，<see cref="Note"/> 說明原因
/// （例如 default constraint 已併入同一批新增欄位的語句）。<see cref="Warnings"/> 例如「時間精度可能改變」。
/// </summary>
public sealed record ItemSql(
    SchemaDifference Difference,
    IReadOnlyList<SqlStatement> Statements,
    IReadOnlyList<string> Warnings,
    string? Note = null);

/// <summary>產生把目標更新成基準的 SQL；每種資料庫一個實作，輸出該資料庫的語法。</summary>
public interface ISqlGenerator
{
    DatabaseKind Kind { get; }

    /// <summary>
    /// 依 <paramref name="items"/> 的順序產生語句。<paramref name="baseSchema"/> 的種類可以和 <see cref="Kind"/> 不同
    /// （YAML 對 YAML 跨 DB 比對後產生 SQL 檔案）：table 依通用型別換算，程式物件照原始定義輸出。
    /// </summary>
    /// <exception cref="InvalidOperationException">項目是刪除 table、刪除 column，或需手動處理。</exception>
    IReadOnlyList<ItemSql> Generate(
        IReadOnlyList<SchemaDifference> items, DatabaseSchema baseSchema, DatabaseSchema targetSchema);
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

public sealed class NonTransactionalStatementException(string statement)
    : InvalidOperationException($"不能在交易中執行的語句：{statement}")
{
    public string Statement { get; } = statement;
}
