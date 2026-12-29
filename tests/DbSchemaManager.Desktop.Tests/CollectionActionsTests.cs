using DbSchemaManager.Application.Git;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Desktop.ViewModels;
using DbSchemaManager.Domain;

namespace DbSchemaManager.Desktop.Tests;

/// <summary>比對第三步：對收集清單執行的四個功能與執行結果。</summary>
public sealed class CollectionActionsTests : IDisposable
{
    private readonly string _projectYaml = Directory.CreateTempSubdirectory("dbsm-").FullName;
    private ComparePage _page = null!;

    private CollectionActionsViewModel Actions => _page.Actions;

    private ExecutionResultViewModel Result => _page.Actions.Result;

    public void Dispose() => Directory.Delete(_projectYaml);

    private async Task OpenAsync(DatabaseKind kind = DatabaseKind.SqlServer, string projectYaml = "",
        Func<IReadOnlyList<SqlStatement>, FakeRun>? start = null, bool databaseTarget = false) =>
        _page = await new ComparePage(kind, projectYaml, start, databaseTarget).CollectAsync("dbo.A", "dbo.B", "dbo.C");

    private async Task ExecuteAsync(DatabaseKind kind, Func<IReadOnlyList<SqlStatement>, FakeRun>? start = null)
    {
        await OpenAsync(kind, start: start, databaseTarget: true);
        await Actions.ExecuteCommand.ExecuteAsync(null);
    }

    private void AssertSummary(params (string, string)[] expected) =>
        Assert.Equal(expected, Result.Summary.Select(s => (s.Text, s.Tone)));

    private void AssertRows(params (string, string, string?)[] expected) =>
        Assert.Equal(expected, Result.ResultRows.Select(r => (r.Status, r.Text, r.Error)));

    // 可不可以執行

    [Fact]
    public async Task Actions_need_a_saved_list()
    {
        await OpenAsync();
        Assert.True(Actions.CanAct);
        Assert.False(Actions.NeedsSave);
        Assert.False(Result.HasResult);

        _page.Collection.Move(_page.Collection.Rows.First(), _page.Collection.Rows.ElementAt(1));

        Assert.False(Actions.CanAct);
        Assert.True(Actions.NeedsSave);
        await Actions.GenerateSqlFileCommand.ExecuteAsync(null);
        await Actions.ExecuteCommand.ExecuteAsync(null);
        await Actions.ApplyToYamlCommand.ExecuteAsync(null);
        Assert.False(Result.HasResult);
    }

    [Fact]
    public async Task Dropping_an_index_shows_a_warning()
    {
        _page = await new ComparePage().CollectAsync("dbo.D");

        Assert.True(Actions.HasWarnings);
        Assert.Equal("1 個物件", Actions.WarningCount);
        Assert.Equal("IX_Old：包含 DROP 語句", Assert.Single(Assert.Single(Actions.Warnings).Reasons).Text);
    }

    [Fact]
    public async Task Execute_uses_only_the_target_connection()
    {
        await OpenAsync(databaseTarget: true);
        ExecuteTarget? target = null;
        _page.Dialogs.Execute = dialog =>
        {
            target = dialog.Target;
            return false;
        };

        await Actions.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal("ERP", target!.ConfirmName);
    }

    [Fact]
    public async Task Execute_is_disabled_when_the_target_is_a_folder()
    {
        await OpenAsync();

        Assert.False(Actions.CanExecute);
        Assert.True(Actions.CanAct);
        Assert.Equal("目標不是資料庫，無法執行更新", Actions.ExecuteDescription);
    }

    // 產生 SQL 檔案

    [Fact]
    public async Task Sql_file_is_written()
    {
        await OpenAsync();
        _page.Dialogs.SqlFile = dialog =>
        {
            dialog.Path = "/sql/a.sql";
            return true;
        };

        await Actions.GenerateSqlFileCommand.ExecuteAsync(null);

        var path = Path.Combine("/sql", "a.sql");
        Assert.Contains("SQL dbo.A", _page.Files.Files[path]);
        Assert.True(Result.HasResult);
        Assert.Equal("產生 SQL 檔案 結果", Result.ResultTitle);
        AssertSummary(("完成 1", "ok"));
        AssertRows(("✓", path, null));
        Assert.True(Actions.CanAct);
    }

    [Fact]
    public async Task Sql_file_error_is_shown()
    {
        await OpenAsync();
        _page.Dialogs.SqlFile = _ => true;
        _page.Files.Error = new IOException("disk full");

        await Actions.GenerateSqlFileCommand.ExecuteAsync(null);

        AssertSummary(("失敗", "ng"));
        AssertRows();
        Assert.True(Result.HasResultError);
        Assert.Equal("無法寫入 SQL 檔案：disk full", Result.ResultError);
    }

    [Fact]
    public async Task Cancelled_dialogs_keep_the_previous_result()
    {
        await OpenAsync(projectYaml: _projectYaml, databaseTarget: true);
        _page.Dialogs.SqlFile = _ => true;
        await Actions.GenerateSqlFileCommand.ExecuteAsync(null);
        _page.Dialogs.SqlFile = _ => false;
        _page.Dialogs.YamlApply = _ => false;
        _page.Dialogs.Execute = _ => false;

        await Actions.GenerateSqlFileCommand.ExecuteAsync(null);
        await Actions.ApplyToYamlCommand.ExecuteAsync(null);
        await Actions.ExecuteCommand.ExecuteAsync(null);

        Assert.Null(_page.Run);
        Assert.Equal("產生 SQL 檔案 結果", Result.ResultTitle);
        AssertSummary(("完成 1", "ok"));
    }

    // 套用到 YAML 與 Commit

    [Fact]
    public async Task Yaml_is_applied_to_the_target_folder()
    {
        await OpenAsync();
        _page.Folders.Schemas.Remove(ComparePage.TargetFolder);
        _page.Dialogs.YamlApply = dialog =>
        {
            Assert.False(dialog.IsCommit);
            Assert.Equal(ComparePage.TargetFolder, dialog.Folder);
            return true;
        };

        await Actions.ApplyToYamlCommand.ExecuteAsync(null);

        Assert.Equal(["dbo.A", "dbo.B", "dbo.C"], _page.Folders.Schemas[ComparePage.TargetFolder].Tables.Select(t => t.Name));
        Assert.Equal("套用到 YAML 結果", Result.ResultTitle);
        AssertSummary(("完成 3", "ok"));
        AssertRows(("✓", "Table/dbo.A.yaml", null), ("✓", "Table/dbo.B.yaml", null), ("✓", "Table/dbo.C.yaml", null));
        Assert.True(Actions.CanAct);
    }

    [Fact]
    public async Task Yaml_error_is_shown()
    {
        await OpenAsync();
        _page.Dialogs.YamlApply = _ => true;
        _page.Folders.WriteError = new UnauthorizedAccessException("read only");

        await Actions.ApplyToYamlCommand.ExecuteAsync(null);

        AssertSummary(("失敗", "ng"));
        AssertRows();
        Assert.Equal("無法寫入 YAML 資料夾：read only", Result.ResultError);
    }

    [Fact]
    public async Task Commit_applies_to_the_project_yaml_and_commits()
    {
        await OpenCommitAsync();
        var messages = new List<string>();
        _page.Git.OnCommit = message =>
        {
            messages.Add(message);
            return new GitCommitResult("0123456789abcdef");
        };
        _page.Dialogs.YamlApply = dialog =>
        {
            Assert.True(dialog.IsCommit);
            Assert.Equal(_projectYaml, dialog.Folder);
            dialog.Message = " 更新 ";
            return true;
        };

        await Actions.GitCommitCommand.ExecuteAsync(null);

        Assert.Equal(["更新"], messages);
        Assert.Equal(3, _page.Folders.Schemas[_projectYaml].Tables.Count);
        Assert.Equal("Commit 結果", Result.ResultTitle);
        AssertSummary(("完成 3", "ok"), ("commit 0123456", "muted"));
        Assert.Equal(3, Result.ResultRows.Count);
    }

    [Fact]
    public async Task Commit_without_changes_creates_no_commit()
    {
        await OpenCommitAsync();
        _page.Folders.Schemas[_projectYaml] = _page.Folders.Schemas[ComparePage.BaseFolder];
        _page.Git.OnCommit = _ => new GitCommitResult(null);
        _page.Dialogs.YamlApply = _ => true;

        await Actions.GitCommitCommand.ExecuteAsync(null);

        AssertSummary(("沒有異動，未建立 commit", "muted"));
        AssertRows();
    }

    [Fact]
    public async Task Commit_error_is_shown()
    {
        await OpenCommitAsync();
        _page.Git.OnCommit = _ => throw new GitCommandException("no identity");
        _page.Dialogs.YamlApply = _ => true;

        await Actions.GitCommitCommand.ExecuteAsync(null);

        AssertSummary(("失敗", "ng"));
        Assert.Equal("無法套用並 Commit：no identity", Result.ResultError);
    }

    [Fact]
    public async Task Commit_needs_a_project_folder_in_a_git_repo()
    {
        await OpenAsync();
        Assert.False(Actions.CanGitCommit);
        Assert.Equal("沒有選擇專案，不能 Commit", Actions.CommitDescription);

        await OpenAsync(projectYaml: _projectYaml);
        Assert.False(Actions.CanGitCommit);
        Assert.Equal("專案 YAML 資料夾不在 git repo 內，不能 Commit", Actions.CommitDescription);
        await Actions.GitCommitCommand.ExecuteAsync(null);
        Assert.False(Result.HasResult);
    }

    private async Task OpenCommitAsync()
    {
        _page = new ComparePage(projectYaml: _projectYaml);
        _page.Git.Root = _projectYaml;
        await _page.CollectAsync("dbo.A", "dbo.B", "dbo.C");
        Assert.True(Actions.CanGitCommit);
    }

    // 執行更新

    [Theory]
    [InlineData(DatabaseKind.SqlServer, "執行更新結果（ERP，交易模式）")]
    [InlineData(DatabaseKind.Oracle, "執行更新結果（ERP，還原腳本模式）")]
    public async Task Successful_execution_lists_every_statement(DatabaseKind kind, string title)
    {
        await ExecuteAsync(kind);

        Assert.Equal(title, Result.ResultTitle);
        AssertSummary(("全部成功 3", "ok"));
        AssertRows(("✓ 成功", "SQL dbo.A …", null), ("✓ 成功", "SQL dbo.B …", null), ("✓ 成功", "SQL dbo.C …", null));
        AssertFinished("Dispose");
    }

    [Fact]
    public async Task Failed_transaction_waits_for_a_choice()
    {
        await ExecuteAsync(DatabaseKind.SqlServer, s => new FakeRun(s, 3));

        AssertSummary(("第 3 條失敗", "ng"));
        AssertRows(("✓ 成功", "SQL dbo.A …", null), ("✓ 成功", "SQL dbo.B …", null), ("✕ 失敗", "SQL dbo.C …", FakeRun.StatementError));
        Assert.Equal("執行已停在第 3 條。交易尚未 commit，前 2 條已成功的語句尚未生效。", Result.ResultHead);
        Assert.True(Result.HasResultHead);
        Assert.True(Result.ShowTransactionChoice);
        Assert.False(Result.ShowRestoreChoice);
        Assert.True(Result.CanCommit);
        Assert.Equal("Commit 已成功的 2 條", Result.CommitLabel);
        await AssertBlockedAsync();
    }

    [Fact]
    public async Task Transaction_that_can_only_roll_back_disables_commit()
    {
        await ExecuteAsync(DatabaseKind.SqlServer, s => new FakeRun(s, 2) { CanCommit = false });

        Assert.True(Result.ShowTransactionChoice);
        Assert.False(Result.CanCommit);
        Assert.Equal("執行已停在第 2 條。資料庫已把交易標成只能 Rollback，前 1 條已成功的語句尚未生效。", Result.ResultHead);
    }

    [Fact]
    public async Task Rollback_restores_every_statement()
    {
        await ExecuteAsync(DatabaseKind.SqlServer, s => new FakeRun(s, 2));

        await Result.RollbackCommand.ExecuteAsync(null);

        AssertSummary(("已 Rollback，資料庫維持執行前狀態", "muted"));
        AssertRows(("↶ 已 Rollback", "SQL dbo.A …", null), ("✕ 失敗", "SQL dbo.B …", FakeRun.StatementError), ("– 未執行", "SQL dbo.C …", null));
        AssertFinished("Rollback", "Dispose");
    }

    [Fact]
    public async Task Rollback_when_the_first_statement_failed()
    {
        await ExecuteAsync(DatabaseKind.SqlServer, s => new FakeRun(s, 1));

        await Result.RollbackCommand.ExecuteAsync(null);

        AssertSummary(("已 Rollback，資料庫維持執行前狀態", "muted"));
        AssertFinished("Rollback", "Dispose");
    }

    [Fact]
    public async Task Commit_keeps_the_succeeded_statements()
    {
        await ExecuteAsync(DatabaseKind.SqlServer, s => new FakeRun(s, 2));

        await Result.CommitCommand.ExecuteAsync(null);

        AssertSummary(("已 commit 1 條", "ok"), ("失敗 1", "ng"), ("未執行 1", "muted"));
        AssertRows(("✓ 成功", "SQL dbo.A …", null), ("✕ 失敗", "SQL dbo.B …", FakeRun.StatementError), ("– 未執行", "SQL dbo.C …", null));
        AssertFinished("Commit", "Dispose");
    }

    [Fact]
    public async Task Rollback_by_the_database_needs_no_choice()
    {
        await ExecuteAsync(DatabaseKind.SqlServer, s => new FakeRun(s, 2).RolledBackByDatabase());

        AssertSummary(("第 2 條失敗", "ng"), ("資料庫已自動 Rollback，維持執行前狀態", "muted"));
        AssertFinished("Dispose");
    }

    [Theory]
    [InlineData(DatabaseKind.SqlServer)]
    [InlineData(DatabaseKind.Oracle)]
    public async Task Error_while_finishing_is_shown_and_can_be_retried(DatabaseKind kind)
    {
        await ExecuteAsync(kind, s => new FakeRun(s, 2) { FinishError = new InvalidOperationException("connection lost") });
        var finish = kind == DatabaseKind.SqlServer ? Result.RollbackCommand : Result.RestoreCommand;

        await finish.ExecuteAsync(null);

        Assert.Equal("connection lost", Result.ResultError);
        Assert.Equal(kind == DatabaseKind.SqlServer, Result.ShowTransactionChoice);
        Assert.Equal(kind == DatabaseKind.Oracle, Result.ShowRestoreChoice);
        await AssertBlockedAsync();

        _page.Run!.FinishError = null;
        await finish.ExecuteAsync(null);

        Assert.True(Actions.CanAct);
        Assert.False(Result.HasResultHead);
    }

    [Fact]
    public async Task Failed_execution_with_restore_script_waits_for_a_choice()
    {
        await ExecuteAsync(DatabaseKind.Oracle, s => new FakeRun(s, 3));

        AssertSummary(("第 3 條失敗", "ng"));
        Assert.Equal("執行已停在第 3 條。此資料庫的 DDL 會自動 commit，前 2 條已經生效。", Result.ResultHead);
        Assert.Equal("UNDO dbo.B\nUNDO dbo.A", Result.RestoreScript);
        Assert.True(Result.HasRestoreScript);
        Assert.True(Result.ShowRestoreChoice);
        Assert.False(Result.ShowTransactionChoice);
        Assert.Equal("保留已執行的 2 條", Result.KeepLabel);
        await AssertBlockedAsync();
    }

    [Fact]
    public async Task Restore_runs_the_script()
    {
        await ExecuteAsync(DatabaseKind.Oracle, s => new FakeRun(s, 2));

        await Result.RestoreCommand.ExecuteAsync(null);

        AssertSummary(("已執行還原腳本，結構已回到執行前狀態", "muted"));
        AssertRows(
            ("↶ 已還原", "SQL dbo.A …", null), ("✕ 失敗", "SQL dbo.B …", FakeRun.StatementError), ("– 未執行", "SQL dbo.C …", null),
            ("↶ 還原成功", "UNDO dbo.A", null));
        AssertFinished("Restore", "Dispose");
    }

    [Fact]
    public async Task Failed_restore_asks_to_check_the_target()
    {
        await ExecuteAsync(DatabaseKind.Oracle, s => new FakeRun(s, 3) { FailedRestore = "UNDO dbo.B" });

        await Result.RestoreCommand.ExecuteAsync(null);

        AssertSummary(("還原腳本有 1 條失敗，請手動確認目標結構", "ng"));
        Assert.Equal(("✕ 還原失敗", "UNDO dbo.B", FakeRun.StatementError), Result.ResultRows.Skip(3).Select(r => (r.Status, r.Text, r.Error)).First());
        AssertFinished("Restore", "Dispose");
    }

    [Fact]
    public async Task Keep_leaves_the_succeeded_statements()
    {
        await ExecuteAsync(DatabaseKind.Oracle, s => new FakeRun(s, 2));

        Result.KeepCommand.Execute(null);

        AssertSummary(("已保留 1 條", "ok"), ("失敗 1", "ng"), ("未執行 1", "muted"));
        AssertRows(("✓ 成功", "SQL dbo.A …", null), ("✕ 失敗", "SQL dbo.B …", FakeRun.StatementError), ("– 未執行", "SQL dbo.C …", null));
        AssertFinished("Keep", "Dispose");
    }

    [Fact]
    public async Task Connection_error_is_shown_and_the_list_can_run_again()
    {
        await ExecuteAsync(DatabaseKind.SqlServer, _ => throw new InvalidOperationException("Login failed"));

        AssertSummary(("無法執行", "ng"));
        AssertRows();
        Assert.Equal("Login failed", Result.ResultError);
        Assert.True(Actions.CanAct);
    }

    [Fact]
    public async Task Next_action_clears_the_previous_result()
    {
        await ExecuteAsync(DatabaseKind.Oracle, s => new FakeRun(s, 2) { FinishError = new InvalidOperationException("x") });
        await Result.RestoreCommand.ExecuteAsync(null);
        Result.KeepCommand.Execute(null);
        _page.Run!.FinishError = null;
        Result.KeepCommand.Execute(null);
        Assert.Equal("x", Result.ResultError);
        _page.Dialogs.SqlFile = _ => true;

        await Actions.GenerateSqlFileCommand.ExecuteAsync(null);

        Assert.Equal("", Result.ResultError);
        AssertSummary(("完成 1", "ok"));
        Assert.Single(Result.ResultRows);
    }

    /// <summary>還沒選擇怎麼處理失敗的執行時，四個功能都不能使用。</summary>
    private async Task AssertBlockedAsync()
    {
        var run = _page.Run;
        Assert.False(Actions.CanAct);
        Assert.False(Actions.CanGitCommit);
        await Actions.ExecuteCommand.ExecuteAsync(null);
        await Actions.GenerateSqlFileCommand.ExecuteAsync(null);
        await Actions.ApplyToYamlCommand.ExecuteAsync(null);
        Assert.Same(run, _page.Run);
        Assert.DoesNotContain("Dispose", run!.Calls);
    }

    private void AssertFinished(params string[] calls)
    {
        Assert.Equal(calls, _page.Run!.Calls);
        Assert.False(Result.ShowTransactionChoice);
        Assert.False(Result.ShowRestoreChoice);
        Assert.False(Result.HasResultHead);
        Assert.False(Result.HasRestoreScript);
        Assert.True(Result.HasResult);
        Assert.True(Actions.CanAct);
    }
}
