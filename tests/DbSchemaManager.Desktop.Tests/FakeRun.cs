using DbSchemaManager.Application.Settings;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Domain;

namespace DbSchemaManager.Desktop.Tests;

/// <summary>執行時由 <paramref name="start"/> 決定結果的資料庫，交易模式與還原腳本模式都使用它。</summary>
internal sealed class FakeExecutor(DatabaseKind kind, Func<IReadOnlyList<SqlStatement>, FakeRun> start)
    : ITransactionalSqlExecutor, IRestorableSqlExecutor
{
    public DatabaseKind Kind => kind;

    public Task<ITransactionRun> ExecuteAsync(
        ConnectionSettings connection, string password, IReadOnlyList<SqlStatement> statements, CancellationToken cancellationToken) =>
        Task.FromResult<ITransactionRun>(start(statements));

    Task<IRestorableRun> IRestorableSqlExecutor.ExecuteAsync(
        ConnectionSettings connection, string password, IReadOnlyList<SqlStatement> statements, CancellationToken cancellationToken) =>
        Task.FromResult<IRestorableRun>(start(statements));
}

/// <summary>第 <paramref name="failed"/> 條失敗、後面的語句不執行；0 表示全部成功。狀態的變化與實際的執行程式相同。</summary>
internal sealed class FakeRun(IReadOnlyList<SqlStatement> statements, int failed = 0) : ITransactionRun, IRestorableRun
{
    public const string StatementError = "Invalid object";

    private readonly List<StatementResult> _results = statements.Select((s, i) =>
        failed == 0 || i + 1 < failed ? new StatementResult(s.Text, StatementStatus.Succeeded)
        : i + 1 == failed ? new StatementResult(s.Text, StatementStatus.Failed, StatementError)
        : new StatementResult(s.Text, StatementStatus.NotRun)).ToList();

    private readonly List<StatementResult> _restoreResults = [];

    /// <summary>依序記錄呼叫過的動作。</summary>
    public List<string> Calls { get; } = [];

    /// <summary>還原腳本中執行失敗的語句。</summary>
    public string? FailedRestore { get; init; }

    /// <summary>選擇 Rollback、Commit 或還原時發生的錯誤，例如連線中斷。</summary>
    public Exception? FinishError { get; set; }

    public IReadOnlyList<StatementResult> Results => _results;
    public IReadOnlyList<StatementResult> RestoreResults => _restoreResults;
    public bool HasFailed => failed > 0;
    public bool CanCommit { get; init; } = true;
    public bool IsCompleted { get; private set; } = failed == 0;

    /// <summary>資料庫在語句失敗時已自動 Rollback。</summary>
    public FakeRun RolledBackByDatabase()
    {
        Replace(StatementStatus.RolledBack);
        IsCompleted = true;
        return this;
    }

    public Task CommitAsync(CancellationToken cancellationToken) => Finish("Commit", () => { });

    public Task RollbackAsync(CancellationToken cancellationToken) => Finish("Rollback", () => Replace(StatementStatus.RolledBack));

    public Task RestoreAsync(CancellationToken cancellationToken) => Finish("Restore", () =>
    {
        _restoreResults.AddRange(RestoreScript.For(statements, _results).Select(text => text == FailedRestore
            ? new StatementResult(text, StatementStatus.Failed, StatementError)
            : new StatementResult(text, StatementStatus.Succeeded)));
        Replace(StatementStatus.Restored);
    });

    public void Keep() => _ = Finish("Keep", () => { });

    public ValueTask DisposeAsync()
    {
        Calls.Add("Dispose");
        return ValueTask.CompletedTask;
    }

    private Task Finish(string call, Action finish)
    {
        Calls.Add(call);
        if (FinishError is not null)
        {
            return Task.FromException(FinishError);
        }

        finish();
        IsCompleted = true;
        return Task.CompletedTask;
    }

    private void Replace(StatementStatus status)
    {
        for (var i = 0; i < _results.Count; i++)
        {
            if (_results[i].Status == StatementStatus.Succeeded)
            {
                _results[i] = _results[i] with { Status = status };
            }
        }
    }
}
