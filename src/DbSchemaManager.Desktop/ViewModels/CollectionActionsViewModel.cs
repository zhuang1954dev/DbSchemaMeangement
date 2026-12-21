using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Desktop.Services;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>未收集的項目表格的一列。</summary>
public sealed record SkippedRow(string ObjectKind, string Name, string ChildLabel, string Tag, bool IsManual, string Reason)
{
    public bool HasChild => ChildLabel.Length > 0;
}

/// <summary>結果面板的一列：狀態與語句第一行；失敗時 <see cref="Error"/> 為錯誤訊息。</summary>
public sealed record ResultRow(string Status, string Tone, string Text, string? Error = null, double StatusWidth = 100)
{
    public bool HasError => Error is not null;
    public bool IsOk => Tone == "ok";
    public bool IsNg => Tone == "ng";
    public bool IsMuted => Tone == "muted";
}

/// <summary>結果面板標題旁的摘要片段；<see cref="Tone"/> 為 ok、ng 或 muted。</summary>
public sealed record SummaryPart(string Text, string Tone)
{
    public bool IsOk => Tone == "ok";
    public bool IsNg => Tone == "ng";
    public bool IsMuted => Tone == "muted";
}

public sealed record CollectionActionsContext(
    CompareResult Compare,
    CollectionSqlService Sql,
    PasswordCache Passwords,
    IDialogService Dialogs,
    IReadOnlyList<ExecuteTarget> Targets,
    ExecuteTarget? PreselectTarget,
    string SqlFolder);

/// <summary>比對第三步的警告、對收集清單執行、執行結果、SQL 預覽與未收集的項目。</summary>
public sealed partial class CollectionActionsViewModel : ObservableObject
{
    private readonly CollectionViewModel _collection;
    private readonly DiffViewModel _diff;
    private readonly CollectionActionsContext _context;
    private readonly DatabaseKind _previewKind;

    // 執行更新失敗、等使用者選擇的執行
    private ITransactionRun? _transactionRun;
    private IRestorableRun? _restorableRun;
    private CollectionSql? _executed;

    // 失敗後使用者已選擇 Rollback 或 Commit；沒有選擇就結束的交易是資料庫自動 Rollback
    private bool _chosen;
    private string _executedTitle = "";

    public CollectionActionsViewModel(CollectionViewModel collection, DiffViewModel diff, CollectionActionsContext context)
    {
        _collection = collection;
        _diff = diff;
        _context = context;
        _previewKind = context.Sql.CanGenerate(context.Compare.TargetKind)
            ? context.Compare.TargetKind
            : context.Sql.GeneratorKinds[0];
        Skipped = diff.Selection.Items.Where(i => i.IsBlocked).Select(i => new SkippedRow(
            i.Difference.ObjectKind.ToString(),
            i.Difference.ObjectName,
            i.Difference.ChildKind is null or SchemaChildKind.Definition ? "" : i.Difference.ChildName ?? "",
            i.Difference.Restriction == DifferenceRestriction.ManualHandling ? "需手動處理" : "不支援",
            i.Difference.Restriction == DifferenceRestriction.ManualHandling,
            i.BlockedReason ?? "")).ToList();
        collection.StateChanged += Refresh;
        Refresh();
    }

    public IReadOnlyList<SkippedRow> Skipped { get; }

    public bool HasSkipped => Skipped.Count > 0;

    [ObservableProperty] private IReadOnlyList<CollectionWarning> _warnings = [];
    [ObservableProperty] private string _preview = "";
    [ObservableProperty] private bool _needsSave;
    [ObservableProperty] private bool _canAct;
    [ObservableProperty] private bool _isBusy;

    public bool HasWarnings => Warnings.Count > 0;

    public string WarningCount => $"{Warnings.Count} 則";

    // 結果面板
    [ObservableProperty] private bool _hasResult;
    [ObservableProperty] private string _resultTitle = "";
    [ObservableProperty] private IReadOnlyList<SummaryPart> _summary = [];
    [ObservableProperty] private IReadOnlyList<ResultRow> _resultRows = [];
    [ObservableProperty] private string _resultHead = "";
    [ObservableProperty] private bool _showTransactionChoice;
    [ObservableProperty] private bool _canCommit;
    [ObservableProperty] private string _commitLabel = "";
    [ObservableProperty] private bool _showRestoreChoice;
    [ObservableProperty] private string _keepLabel = "";
    [ObservableProperty] private string _restoreScript = "";
    [ObservableProperty] private string _resultError = "";

    public bool HasResultHead => ResultHead.Length > 0;

    public bool HasRestoreScript => RestoreScript.Length > 0;

    public bool HasResultError => ResultError.Length > 0;

    partial void OnWarningsChanged(IReadOnlyList<CollectionWarning> value)
    {
        OnPropertyChanged(nameof(HasWarnings));
        OnPropertyChanged(nameof(WarningCount));
    }

    partial void OnResultHeadChanged(string value) => OnPropertyChanged(nameof(HasResultHead));

    partial void OnRestoreScriptChanged(string value) => OnPropertyChanged(nameof(HasRestoreScript));

    partial void OnResultErrorChanged(string value) => OnPropertyChanged(nameof(HasResultError));

    private IReadOnlyList<SchemaDifference> Items => _diff.Selection.Selected.Select(i => i.Difference).ToList();

    private CollectionSql Generate(DatabaseKind kind) => _context.Sql.Generate(kind, Items, _context.Compare);

    private void Refresh()
    {
        var sql = Generate(_previewKind);
        Preview = sql.Preview;
        Warnings = CollectionSqlService.Warnings(sql, _diff.Selection.Items);
        NeedsSave = _collection.IsDirty;
        CanAct = !_collection.IsDirty && _collection.Count > 0 && !IsBusy
            && _transactionRun is null && _restorableRun is null;
    }

    partial void OnIsBusyChanged(bool value) => Refresh();

    [RelayCommand]
    private Task CopyPreviewAsync() => _context.Dialogs.CopyAsync(Preview);

    [RelayCommand]
    private async Task GenerateSqlFileAsync()
    {
        if (!CanAct || _transactionRun is not null || _restorableRun is not null)
        {
            return;
        }

        var dialog = new SqlFileDialogViewModel(
            _context.Sql.GeneratorKinds, _previewKind, _context.SqlFolder, DateTime.Today, Generate);
        if (!await _context.Dialogs.ShowSqlFileAsync(dialog))
        {
            return;
        }

        ClearResult();
        ResultTitle = "產生 SQL 檔案 結果";
        try
        {
            var paths = _context.Sql.Save(dialog.Files, dialog.OutputFolder);
            Summary = [new($"完成 {paths.Count}", "ok")];
            ResultRows = paths.Select(p => new ResultRow("✓", "ok", p, StatusWidth: 20)).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Summary = [new("失敗", "ng")];
            ResultError = $"無法寫入 SQL 檔案：{ex.Message}";
        }

        HasResult = true;
    }

    [RelayCommand]
    private async Task ExecuteAsync()
    {
        if (!CanAct || _transactionRun is not null || _restorableRun is not null)
        {
            return;
        }

        var sql = Generate(_previewKind);
        var dialog = new ExecuteDialogViewModel(
            _context.Targets, _context.PreselectTarget, _context.Sql, sql, _context.Passwords);
        if (!await _context.Dialogs.ShowExecuteAsync(dialog) || dialog.SelectedTarget is not { } target)
        {
            return;
        }

        var password = dialog.EffectivePassword;
        var connection = target.Connection;
        ClearResult();
        _chosen = false;
        _executed = sql;
        _executedTitle = $"執行更新結果（{target.Label}，{(dialog.UsesTransaction ? "交易模式" : "還原腳本模式")}）";
        ResultTitle = _executedTitle;
        IsBusy = true;
        try
        {
            if (dialog.UsesTransaction)
            {
                var run = await _context.Sql.ExecuteInTransactionAsync(connection, password, sql.Statements, CancellationToken.None);
                _context.Passwords.Set(connection.Id, password);
                _transactionRun = run;
                ShowTransaction();
            }
            else
            {
                var run = await _context.Sql.ExecuteWithRestoreAsync(connection, password, sql.Statements, CancellationToken.None);
                _context.Passwords.Set(connection.Id, password);
                _restorableRun = run;
                ShowRestorable();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _context.Passwords.Remove(connection.Id);
            Summary = [new("無法執行", "ng")];
            ResultError = ex.Message;
            HasResult = true;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private Task RollbackAsync() => FinishTransactionAsync(run => run.RollbackAsync(CancellationToken.None));

    [RelayCommand]
    private Task CommitAsync() => FinishTransactionAsync(run => run.CommitAsync(CancellationToken.None));

    [RelayCommand]
    private async Task RestoreAsync()
    {
        if (_restorableRun is not { } run)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await run.RestoreAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ResultError = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }

        ShowRestorable();
    }

    [RelayCommand]
    private void Keep()
    {
        if (_restorableRun is not { } run)
        {
            return;
        }

        run.Keep();
        ShowRestorable();
    }

    private async Task FinishTransactionAsync(Func<ITransactionRun, Task> finish)
    {
        if (_transactionRun is not { } run)
        {
            return;
        }

        _chosen = true;
        IsBusy = true;
        try
        {
            await finish(run);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ResultError = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }

        ShowTransaction();
    }

    private void ShowTransaction()
    {
        var run = _transactionRun!;
        var results = run.Results;
        var ok = results.Count(r => r.Status is StatementStatus.Succeeded);
        var failed = FailedNumber(results);
        ResultRows = Rows(results);
        ShowTransactionChoice = !run.IsCompleted;
        ResultHead = "";
        if (!run.HasFailed)
        {
            Summary = [new($"全部成功 {results.Count}", "ok")];
        }
        else if (!run.IsCompleted)
        {
            Summary = [new($"第 {failed} 條失敗", "ng")];
            CanCommit = run.CanCommit;
            CommitLabel = $"Commit 已成功的 {ok} 條";
            ResultHead = run.CanCommit
                ? $"執行已停在第 {failed} 條。交易尚未 commit，前 {ok} 條已成功的語句尚未生效。"
                : $"執行已停在第 {failed} 條。資料庫已把交易標成只能 Rollback，前 {ok} 條已成功的語句尚未生效。";
        }
        else if (!_chosen)
        {
            Summary = [new($"第 {failed} 條失敗", "ng"), new("資料庫已自動 Rollback，維持執行前狀態", "muted")];
        }
        else if (results.Any(r => r.Status == StatementStatus.RolledBack) || ok == 0)
        {
            Summary = [new("已 Rollback，資料庫維持執行前狀態", "muted")];
        }
        else
        {
            Summary = Counts("已 commit", results);
        }

        HasResult = true;
        if (run.IsCompleted)
        {
            _ = run.DisposeAsync();
            _transactionRun = null;
            Refresh();
        }
    }

    private void ShowRestorable()
    {
        var run = _restorableRun!;
        var results = run.Results;
        var ok = results.Count(r => r.Status is StatementStatus.Succeeded);
        var failed = FailedNumber(results);
        var rows = Rows(results).ToList();
        ShowRestoreChoice = !run.IsCompleted;
        ResultHead = "";
        RestoreScript = "";
        if (!run.HasFailed)
        {
            Summary = [new($"全部成功 {results.Count}", "ok")];
        }
        else if (!run.IsCompleted)
        {
            Summary = [new($"第 {failed} 條失敗", "ng")];
            KeepLabel = $"保留已執行的 {ok} 條";
            ResultHead = $"執行已停在第 {failed} 條。此資料庫的 DDL 會自動 commit，前 {ok} 條已經生效。";
            RestoreScript = _executed!.RestoreText(Application.Sql.RestoreScript.For(_executed.Statements, results)).TrimEnd();
        }
        else if (results.Any(r => r.Status == StatementStatus.Restored) || run.RestoreResults.Count > 0)
        {
            var restoreFailed = run.RestoreResults.Count(r => r.Status == StatementStatus.Failed);
            Summary = restoreFailed == 0
                ? [new("已執行還原腳本，結構已回到執行前狀態", "muted")]
                : [new($"還原腳本有 {restoreFailed} 條失敗，請手動確認目標結構", "ng")];
            rows.AddRange(run.RestoreResults.Select(r => new ResultRow(
                r.Status == StatementStatus.Succeeded ? "↶ 還原成功" : "✕ 還原失敗",
                r.Status == StatementStatus.Succeeded ? "muted" : "ng",
                FirstLine(r.Text), r.Error)));
        }
        else
        {
            Summary = Counts("已保留", results);
        }

        ResultRows = rows;
        HasResult = true;
        if (run.IsCompleted)
        {
            _ = run.DisposeAsync();
            _restorableRun = null;
            Refresh();
        }
    }

    private static int FailedNumber(IReadOnlyList<StatementResult> results) =>
        results.ToList().FindIndex(r => r.Status == StatementStatus.Failed) + 1;

    private static IReadOnlyList<SummaryPart> Counts(string done, IReadOnlyList<StatementResult> results) =>
    [
        new($"{done} {results.Count(r => r.Status == StatementStatus.Succeeded)} 條", "ok"),
        new($"失敗 {results.Count(r => r.Status == StatementStatus.Failed)}", "ng"),
        new($"未執行 {results.Count(r => r.Status == StatementStatus.NotRun)}", "muted"),
    ];

    private static IReadOnlyList<ResultRow> Rows(IReadOnlyList<StatementResult> results) =>
        results.Select(r => r.Status switch
        {
            StatementStatus.Succeeded => new ResultRow("✓ 成功", "ok", FirstLine(r.Text)),
            StatementStatus.Failed => new ResultRow("✕ 失敗", "ng", FirstLine(r.Text), r.Error ?? ""),
            StatementStatus.NotRun => new ResultRow("– 未執行", "muted", FirstLine(r.Text)),
            StatementStatus.RolledBack => new ResultRow("↶ 已 Rollback", "muted", FirstLine(r.Text)),
            _ => new ResultRow("↶ 已還原", "muted", FirstLine(r.Text)),
        }).ToList();

    private static string FirstLine(string text)
    {
        var lines = text.Trim().Split('\n');
        return lines.Length > 1 ? lines[0].TrimEnd() + " …" : lines[0];
    }

    private void ClearResult()
    {
        Summary = [];
        ResultRows = [];
        ResultHead = "";
        RestoreScript = "";
        ResultError = "";
        ShowTransactionChoice = false;
        ShowRestoreChoice = false;
    }
}
