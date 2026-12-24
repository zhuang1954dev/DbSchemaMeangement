using DbSchemaManager.Application.Collections;
using DbSchemaManager.Application.Git;
using DbSchemaManager.Application.Projects;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Desktop.Services;
using DbSchemaManager.Desktop.ViewModels;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Desktop.Tests;

/// <summary>密碼是 <see cref="Password"/> 才能連線的 SQL Server：讀取 schema 與執行 SQL 都使用它。</summary>
internal sealed class FakeServer : ISchemaReader, ITransactionalSqlExecutor
{
    public const string Password = "pw";
    public const string LoginFailed = "Login failed";

    public DatabaseKind Kind => DatabaseKind.SqlServer;

    public Task<DatabaseSchema> ReadAsync(ConnectionSettings connection, string password, CancellationToken cancellationToken)
    {
        Login(password);
        return Task.FromResult(new DatabaseSchema(DatabaseKind.SqlServer, [new Table($"dbo.{connection.Name}", [])]));
    }

    public Task<ITransactionRun> ExecuteAsync(
        ConnectionSettings connection, string password, IReadOnlyList<SqlStatement> statements, CancellationToken cancellationToken)
    {
        Login(password);
        return Task.FromResult<ITransactionRun>(new SucceededRun(statements));
    }

    private static void Login(string password)
    {
        if (password != Password)
        {
            throw new InvalidOperationException(LoginFailed);
        }
    }

    private sealed class SucceededRun(IReadOnlyList<SqlStatement> statements) : ITransactionRun
    {
        public IReadOnlyList<StatementResult> Results { get; } =
            statements.Select(s => new StatementResult(s.Text, StatementStatus.Succeeded)).ToList();

        public bool HasFailed => false;
        public bool CanCommit => true;
        public bool IsCompleted => true;
        public Task CommitAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task RollbackAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

internal sealed class FakeGenerator : ISqlGenerator
{
    public DatabaseKind Kind => DatabaseKind.SqlServer;

    public IReadOnlyList<ItemSql> Generate(
        IReadOnlyList<SchemaDifference> items, DatabaseSchema baseSchema, DatabaseSchema targetSchema) =>
        items.Select(i => new ItemSql(i, [new SqlStatement($"SQL {i.ObjectName}")], [])).ToList();

    public string Script(IEnumerable<SqlStatement> statements) => string.Concat(statements.Select(s => s.Text + "\n"));
}

internal sealed class FakeFolders : ISchemaFolderStore
{
    public Dictionary<string, DatabaseSchema> Schemas { get; } = [];

    public void Write(string folder, DatabaseSchema schema) => Schemas[folder] = schema;

    public DatabaseSchema? Read(string folder) => Schemas.GetValueOrDefault(folder);

    public string RelativePath(SchemaObjectKind kind, string name) => $"{kind}/{name}.yaml";
}

internal sealed class FakeFileWriter : ISqlFileWriter
{
    public void Write(string path, string content) => throw new NotSupportedException();
}

internal sealed class FakeCollections : ICollectionStore
{
    public IReadOnlyList<SavedCollection> List(Guid? projectId) => [];

    public void Save(Guid? projectId, SavedCollection collection)
    {
    }

    public void Delete(Guid? projectId, Guid collectionId)
    {
    }
}

internal sealed class FakeGit : IGitService
{
    public bool IsInRepository(string folder) => false;

    public string? RepositoryRoot(string folder) => null;

    public GitCommitResult Commit(string folder, string message) => throw new NotSupportedException();

    public GitCommitResult InitAndCommit(string folder, string message) => throw new NotSupportedException();
}

/// <summary>只有「執行更新」視窗可以開啟，由 <see cref="Execute"/> 決定輸入的內容；其他視窗都不應該開啟。</summary>
internal sealed class FakeDialogs : IDialogService
{
    public Func<ExecuteDialogViewModel, bool> Execute { get; set; } = _ => throw new NotSupportedException();

    public Task<bool> ShowExecuteAsync(ExecuteDialogViewModel dialog) => Task.FromResult(Execute(dialog));

    public Task<string?> AskPasswordAsync(string connectionName, string initialPassword) => throw new NotSupportedException();

    public Task<bool> ConfirmAsync(string title, string message) => throw new NotSupportedException();

    public Task<bool> AskNewProjectAsync(Func<NewProjectInput, string?> create) => throw new NotSupportedException();

    public Task<string?> PickFolderAsync(string? currentPath) => throw new NotSupportedException();

    public Task<bool> OpenFolderAsync(string path) => throw new NotSupportedException();

    public Task<bool> ShowSqlFileAsync(SqlFileDialogViewModel dialog) => throw new NotSupportedException();

    public Task<bool> ShowYamlApplyAsync(YamlApplyDialogViewModel dialog) => throw new NotSupportedException();

    public Task<IReadOnlyList<SchemaObjectKey>?> AskKeepAsync(KeepObjectsDialogViewModel dialog) => throw new NotSupportedException();

    public Task ShowSqlPreviewAsync(SqlPreviewDialogViewModel dialog) => throw new NotSupportedException();

    public Task<bool> ShowBaselineYamlAsync(BaselineYamlDialogViewModel dialog) => throw new NotSupportedException();

    public Task<bool> ShowGitInitAsync(GitInitDialogViewModel dialog) => throw new NotSupportedException();

    public Task CopyAsync(string text) => throw new NotSupportedException();
}

internal sealed class FakeSettings(AppSettings settings) : ISettingsStore, IFolderCreator
{
    public AppSettings Load() => settings;

    public void Save(AppSettings settings)
    {
    }

    public void EnsureExists(string path)
    {
    }
}
