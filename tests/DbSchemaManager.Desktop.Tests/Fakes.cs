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

/// <summary>讀取任何連線都回傳同一個 schema。</summary>
internal sealed class FakeReader(DatabaseKind kind, DatabaseSchema schema) : ISchemaReader
{
    public DatabaseKind Kind => kind;

    public Task<DatabaseSchema> ReadAsync(ConnectionSettings connection, string password, CancellationToken cancellationToken) =>
        Task.FromResult(schema);
}

/// <summary>每個項目一條兩行的語句，還原語句為 <c>UNDO</c>。</summary>
internal sealed class FakeGenerator(DatabaseKind kind = DatabaseKind.SqlServer) : ISqlGenerator
{
    public DatabaseKind Kind => kind;

    public IReadOnlyList<ItemSql> Generate(
        IReadOnlyList<SchemaDifference> items, DatabaseSchema baseSchema, DatabaseSchema targetSchema) =>
        items.Select(i => new ItemSql(i, [new SqlStatement($"SQL {i.ObjectName}\nGO", Restore: [$"UNDO {i.ObjectName}"])], [])).ToList();

    public string Script(IEnumerable<SqlStatement> statements) => string.Concat(statements.Select(s => s.Text + "\n"));
}

internal sealed class FakeFolders : ISchemaFolderStore
{
    public Dictionary<string, DatabaseSchema> Schemas { get; } = [];

    public Exception? WriteError { get; set; }

    public void Write(string folder, DatabaseSchema schema)
    {
        if (WriteError is not null)
        {
            throw WriteError;
        }

        Schemas[folder] = schema;
    }

    public DatabaseSchema? Read(string folder) => Schemas.GetValueOrDefault(folder);

    public string RelativePath(SchemaObjectKind kind, string name) => $"{kind}/{name}.yaml";
}

internal sealed class FakeFileWriter : ISqlFileWriter
{
    public Dictionary<string, string> Files { get; } = [];

    public Exception? Error { get; set; }

    public void Write(string path, string content)
    {
        if (Error is not null)
        {
            throw Error;
        }

        Files[path] = content;
    }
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
    /// <summary>git repo 的根目錄；null 表示資料夾不在 git repo 內。</summary>
    public string? Root { get; set; }

    public Func<string, GitCommitResult> OnCommit { get; set; } = _ => throw new NotSupportedException();

    public bool IsInRepository(string folder) => Root is not null;

    public string? RepositoryRoot(string folder) => Root;

    public GitCommitResult Commit(string folder, string message) => OnCommit(message);

    public GitCommitResult InitAndCommit(string folder, string message) => throw new NotSupportedException();
}

/// <summary>由各個 <c>Func</c> 決定視窗輸入的內容，回傳 false 表示取消；沒有指定的視窗都不應該開啟。</summary>
internal sealed class FakeDialogs : IDialogService
{
    public Func<ExecuteDialogViewModel, bool> Execute { get; set; } = _ => throw new NotSupportedException();

    public Func<SqlFileDialogViewModel, bool> SqlFile { get; set; } = _ => throw new NotSupportedException();

    public Func<YamlApplyDialogViewModel, bool> YamlApply { get; set; } = _ => throw new NotSupportedException();

    public Task<bool> ShowExecuteAsync(ExecuteDialogViewModel dialog) => Task.FromResult(Execute(dialog));

    public Task<string?> AskPasswordAsync(string connectionName, string initialPassword) => throw new NotSupportedException();

    public Task<bool> ConfirmAsync(string title, string message) => throw new NotSupportedException();

    public Task<bool> AskNewProjectAsync(Func<NewProjectInput, string?> create) => throw new NotSupportedException();

    public Task<string?> PickFolderAsync(string? currentPath) => throw new NotSupportedException();

    public Task<bool> OpenFolderAsync(string path) => throw new NotSupportedException();

    public Task<bool> ShowSqlFileAsync(SqlFileDialogViewModel dialog) => Task.FromResult(SqlFile(dialog));

    public Task<bool> ShowYamlApplyAsync(YamlApplyDialogViewModel dialog) => Task.FromResult(YamlApply(dialog));

    public Task<IReadOnlyList<SchemaObjectKey>?> AskKeepAsync(KeepObjectsDialogViewModel dialog) => throw new NotSupportedException();

    public SqlPreviewDialogViewModel? Preview { get; private set; }

    public Task ShowSqlPreviewAsync(SqlPreviewDialogViewModel dialog)
    {
        Preview = dialog;
        return Task.CompletedTask;
    }

    public Task<bool> ShowBaselineYamlAsync(BaselineYamlDialogViewModel dialog) => throw new NotSupportedException();

    public Task<bool> ShowGitInitAsync(GitInitDialogViewModel dialog) => throw new NotSupportedException();

    public string? Copied { get; private set; }

    public Task CopyAsync(string text)
    {
        Copied = text;
        return Task.CompletedTask;
    }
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
