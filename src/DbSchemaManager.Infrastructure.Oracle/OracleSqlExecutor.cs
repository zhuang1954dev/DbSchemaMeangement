using DbSchemaManager.Application.Settings;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Schema;
using System.Text.RegularExpressions;
using Oracle.ManagedDataAccess.Client;

namespace DbSchemaManager.Infrastructure.Oracle;

/// <summary>
/// 語句依序執行；Oracle 的 DDL 會自動 commit，失敗時以語句附帶的還原語句依相反順序撤銷（ADR 0002）。
/// </summary>
public sealed partial class OracleSqlExecutor : IRestorableSqlExecutor
{
    public DatabaseKind Kind => DatabaseKind.Oracle;

    public async Task<IRestorableRun> ExecuteAsync(
        ConnectionSettings connection,
        string password,
        IReadOnlyList<SqlStatement> statements,
        CancellationToken cancellationToken)
    {
        var oracle = new OracleConnection(OracleConnectionTester.BuildConnectionString(connection, password));
        try
        {
            await oracle.OpenAsync(cancellationToken);
            var run = new Run(oracle, statements);
            await run.ExecuteAsync(cancellationToken);
            return run;
        }
        catch
        {
            await oracle.DisposeAsync();
            throw;
        }
    }

    private sealed class Run(OracleConnection oracle, IReadOnlyList<SqlStatement> statements) : IRestorableRun
    {
        private readonly List<StatementResult> _results = [];
        private readonly List<StatementResult> _restoreResults = [];

        public IReadOnlyList<StatementResult> Results => _results;

        public IReadOnlyList<StatementResult> RestoreResults => _restoreResults;

        public bool HasFailed => _results.Any(r => r.Status == StatementStatus.Failed);

        public bool IsCompleted { get; private set; }

        public async Task ExecuteAsync(CancellationToken cancellationToken)
        {
            for (var i = 0; i < statements.Count; i++)
            {
                var error = await TryExecuteAsync(statements[i].Text, cancellationToken);
                if (error is not null)
                {
                    _results.Add(new StatementResult(statements[i].Text, StatementStatus.Failed, error));
                    _results.AddRange(statements.Skip(i + 1).Select(s => new StatementResult(s.Text, StatementStatus.NotRun)));
                    return;
                }

                _results.Add(new StatementResult(statements[i].Text, StatementStatus.Succeeded));
            }

            IsCompleted = true;
        }

        /// <summary>還原語句失敗時繼續執行其餘的還原語句，並記錄錯誤。</summary>
        public async Task RestoreAsync(CancellationToken cancellationToken)
        {
            EnsureOpen();
            foreach (var text in RestoreScript.For(statements, _results))
            {
                var error = await TryExecuteAsync(text, cancellationToken);
                _restoreResults.Add(new StatementResult(text, error is null ? StatementStatus.Succeeded : StatementStatus.Failed, error));
            }

            for (var i = 0; i < _results.Count; i++)
            {
                if (_results[i].Status == StatementStatus.Succeeded)
                {
                    _results[i] = _results[i] with { Status = StatementStatus.Restored };
                }
            }

            IsCompleted = true;
        }

        public void Keep()
        {
            EnsureOpen();
            IsCompleted = true;
        }

        private async Task<string?> TryExecuteAsync(string text, CancellationToken cancellationToken)
        {
            try
            {
                await using var command = oracle.CreateCommand();
                command.CommandText = text;
                command.CommandTimeout = 0;
                await command.ExecuteNonQueryAsync(cancellationToken);
                return await CompileErrorsAsync(text, cancellationToken);
            }
            catch (OracleException e)
            {
                return e.Message;
            }
        }

        /// <summary>程式物件編譯失敗時 Oracle 仍會建立（狀態為 INVALID）而不拋出例外，從 USER_ERRORS 取出錯誤。</summary>
        private async Task<string?> CompileErrorsAsync(string text, CancellationToken cancellationToken)
        {
            var match = ProgramObject().Match(text);
            if (!match.Success)
            {
                return null;
            }

            var name = SchemaNames.Unqualified(match.Groups["name"].Value);
            name = name.StartsWith('"') ? name.Trim('"') : name.ToUpperInvariant();
            var type = Regex.Replace(match.Groups["type"].Value.ToUpperInvariant(), @"\s+", " ");

            await using var command = oracle.CreateCommand();
            command.CommandText = """
                SELECT line || ' 行：' || text FROM user_errors
                WHERE name = :name AND type = :type AND attribute = 'ERROR'
                ORDER BY sequence
                """;
            command.BindByName = true;
            command.Parameters.Add("name", name);
            command.Parameters.Add("type", type);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var errors = new List<string>();
            while (await reader.ReadAsync(cancellationToken))
            {
                errors.Add($"{name} 第 {reader.GetString(0)}");
            }

            return errors.Count == 0 ? null : "編譯錯誤：" + string.Join("\n", errors);
        }

        private void EnsureOpen()
        {
            if (IsCompleted)
            {
                throw new InvalidOperationException("執行已經結束");
            }
        }

        public async ValueTask DisposeAsync() => await oracle.DisposeAsync();
    }

    [GeneratedRegex(@"^\s*CREATE\s+(OR\s+REPLACE\s+)?(EDITIONABLE\s+|NONEDITIONABLE\s+)?(?<type>PROCEDURE|FUNCTION|TRIGGER|VIEW|TYPE\s+BODY|TYPE|PACKAGE\s+BODY|PACKAGE)\s+(?<name>(""[^""]+""|[\w$#]+)(\.(""[^""]+""|[\w$#]+))?)",
        RegexOptions.IgnoreCase)]
    private static partial Regex ProgramObject();
}
