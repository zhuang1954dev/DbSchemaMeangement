using DbSchemaManager.Application.Settings;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Domain;
using Microsoft.Data.SqlClient;

namespace DbSchemaManager.Infrastructure.SqlServer;

/// <summary>所有語句在同一個交易中依序執行，每條語句一個 batch（CREATE VIEW 等語句必須是 batch 的第一句）。</summary>
public sealed class SqlServerSqlExecutor : ITransactionalSqlExecutor
{
    public DatabaseKind Kind => DatabaseKind.SqlServer;

    public async Task<ITransactionRun> ExecuteAsync(
        ConnectionSettings connection,
        string password,
        IReadOnlyList<SqlStatement> statements,
        CancellationToken cancellationToken)
    {
        if (statements.FirstOrDefault(s => !s.CanRunInTransaction) is { } blocked)
        {
            throw new NonTransactionalStatementException(blocked.Text);
        }

        var sql = new SqlConnection(SqlServerConnectionTester.BuildConnectionString(connection, password));
        try
        {
            await sql.OpenAsync(cancellationToken);
            var transaction = (SqlTransaction)await sql.BeginTransactionAsync(cancellationToken);
            var run = new Run(sql, transaction);
            await run.ExecuteAsync(statements, cancellationToken);
            return run;
        }
        catch
        {
            await sql.DisposeAsync();
            throw;
        }
    }

    private sealed class Run(SqlConnection sql, SqlTransaction transaction) : ITransactionRun
    {
        private readonly List<StatementResult> _results = [];

        public IReadOnlyList<StatementResult> Results => _results;

        public bool HasFailed => _results.Any(r => r.Status == StatementStatus.Failed);

        public bool CanCommit { get; private set; }

        public bool IsCompleted { get; private set; }

        public async Task ExecuteAsync(IReadOnlyList<SqlStatement> statements, CancellationToken cancellationToken)
        {
            for (var i = 0; i < statements.Count; i++)
            {
                try
                {
                    await using var command = sql.CreateCommand();
                    command.Transaction = transaction;
                    command.CommandText = statements[i].Text;
                    command.CommandTimeout = 0;
                    await command.ExecuteNonQueryAsync(cancellationToken);
                    _results.Add(new StatementResult(statements[i].Text, StatementStatus.Succeeded));
                }
                catch (SqlException e)
                {
                    _results.Add(new StatementResult(statements[i].Text, StatementStatus.Failed, e.Message));
                    _results.AddRange(statements.Skip(i + 1).Select(s => new StatementResult(s.Text, StatementStatus.NotRun)));
                    await AfterFailureAsync(cancellationToken);
                    return;
                }
            }

            await CommitAsync(cancellationToken);
        }

        /// <summary>
        /// XACT_STATE()：1 可以 commit；-1 只能 Rollback；0 交易已被資料庫復原（例如嚴重等級高的錯誤）。
        /// </summary>
        private async Task AfterFailureAsync(CancellationToken cancellationToken)
        {
            await using var command = sql.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "SELECT XACT_STATE()";
            var state = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
            CanCommit = state == 1;
            if (state == 0)
            {
                MarkRolledBack();
                IsCompleted = true;
            }
        }

        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            EnsureOpen();
            if (HasFailed && !CanCommit)
            {
                throw new InvalidOperationException("交易已無法 commit，只能 Rollback");
            }

            await transaction.CommitAsync(cancellationToken);
            IsCompleted = true;
            CanCommit = false;
        }

        public async Task RollbackAsync(CancellationToken cancellationToken)
        {
            EnsureOpen();
            await transaction.RollbackAsync(cancellationToken);
            MarkRolledBack();
            IsCompleted = true;
            CanCommit = false;
        }

        private void MarkRolledBack()
        {
            for (var i = 0; i < _results.Count; i++)
            {
                if (_results[i].Status == StatementStatus.Succeeded)
                {
                    _results[i] = _results[i] with { Status = StatementStatus.RolledBack };
                }
            }
        }

        private void EnsureOpen()
        {
            if (IsCompleted)
            {
                throw new InvalidOperationException("交易已經結束");
            }
        }

        public async ValueTask DisposeAsync()
        {
            await transaction.DisposeAsync();
            await sql.DisposeAsync();
        }
    }
}
