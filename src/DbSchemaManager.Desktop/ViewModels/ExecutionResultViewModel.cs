using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Sql;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>
/// 結果面板的一列：狀態、所屬的項目與語句第一行；失敗時 <see cref="Error"/> 為錯誤訊息。
/// <see cref="Sql"/> 只有需手動處理的項目才有，供「複製 SQL」使用。
/// </summary>
public sealed record ResultRow(
    string Status, string Tone, string Text, string? Error = null, double StatusWidth = 100, string? Item = null, string? Sql = null)
{
    public bool HasItem => Item is not null;
    public bool HasSql => Sql is not null;
    public bool IsWarn => Tone == "warn";
    public bool HasError => Error is not null;
    public bool IsOk => Tone == "ok";
    public bool IsNg => Tone == "ng";
    public bool IsMuted => Tone == "muted";
}

/// <summary>結果面板標題旁的摘要片段；<see cref="Tone"/> 為 ok、ng、warn 或 muted。</summary>
public sealed record SummaryPart(string Text, string Tone)
{
    public bool IsWarn => Tone == "warn";
    public bool IsOk => Tone == "ok";
    public bool IsNg => Tone == "ng";
    public bool IsMuted => Tone == "muted";
}

/// <summary>比對第三步的執行結果：摘要、逐條結果，以及執行更新失敗後的 Rollback、Commit、還原與保留。</summary>
public sealed partial class ExecutionResultViewModel(Func<string, Task> copy) : ObservableObject
{
    // 執行更新失敗、等使用者選擇的執行
    private ITransactionRun? _transactionRun;
    private IRestorableRun? _restorableRun;
    private CollectionSql? _executed;

    // 失敗後使用者已選擇 Rollback 或 Commit；沒有選擇就結束的交易是資料庫自動 Rollback
    private bool _chosen;

    /// <summary>執行更新失敗，使用者還沒選擇怎麼處理。</summary>
    public bool IsPending => _transactionRun is not null || _restorableRun is not null;

    /// <summary>執行已結束，不再是 <see cref="IsPending"/>。</summary>
    public event Action? Completed;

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

    partial void OnResultHeadChanged(string value) => OnPropertyChanged(nameof(HasResultHead));

    partial void OnRestoreScriptChanged(string value) => OnPropertyChanged(nameof(HasRestoreScript));

    partial void OnResultErrorChanged(string value) => OnPropertyChanged(nameof(HasResultError));

    /// <summary>清除上一次的結果，換成 <paramref name="title"/> 的標題。</summary>
    public void Start(string title)
    {
        ResultTitle = title;
        Summary = [];
        ResultRows = [];
        ResultHead = "";
        RestoreScript = "";
        ResultError = "";
        ShowTransactionChoice = false;
        ShowRestoreChoice = false;
    }

    /// <summary>列出寫出的檔案。</summary>
    public void ShowFiles(IReadOnlyList<SummaryPart> summary, IEnumerable<string> paths)
    {
        Summary = summary;
        ResultRows = paths.Select(p => new ResultRow("✓", "ok", p, StatusWidth: 20)).ToList();
        HasResult = true;
    }

    public void ShowError(string summary, string error)
    {
        Summary = [new(summary, "ng")];
        ResultError = error;
        HasResult = true;
    }

    /// <summary>交易模式的執行；失敗且交易還沒結束時，等使用者選擇 Rollback 或 Commit。</summary>
    public void Show(ITransactionRun run, CollectionSql executed)
    {
        _transactionRun = run;
        _executed = executed;
        _chosen = false;
        ShowTransaction();
    }

    /// <summary>還原腳本模式的執行；失敗時等使用者選擇還原或保留。</summary>
    public void Show(IRestorableRun run, CollectionSql executed)
    {
        _restorableRun = run;
        _executed = executed;
        ShowRestorable();
    }

    [RelayCommand]
    private Task CopySqlAsync(ResultRow row) => copy(row.Sql!);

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

        try
        {
            await run.RestoreAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ResultError = ex.Message;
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
        try
        {
            await finish(run);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ResultError = ex.Message;
        }

        ShowTransaction();
    }

    private void ShowTransaction()
    {
        var run = _transactionRun!;
        var results = run.Results;
        var ok = results.Count(r => r.Status is StatementStatus.Succeeded);
        var failed = FailedNumber(results);
        ResultRows = WithManual(Rows(results));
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

        AddManualSummary();
        HasResult = true;
        if (run.IsCompleted)
        {
            _ = run.DisposeAsync();
            _transactionRun = null;
            Completed?.Invoke();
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

        AddManualSummary();
        ResultRows = WithManual(rows);
        HasResult = true;
        if (run.IsCompleted)
        {
            _ = run.DisposeAsync();
            _restorableRun = null;
            Completed?.Invoke();
        }
    }

    private void AddManualSummary()
    {
        if (_executed!.ManualItems.Count > 0)
        {
            Summary = [.. Summary, new($"需手動處理 {_executed.ManualItems.Count}", "warn")];
        }
    }

    /// <summary>最後列出沒有執行的需手動處理項目。</summary>
    private IReadOnlyList<ResultRow> WithManual(IEnumerable<ResultRow> rows) =>
    [
        .. rows,
        .. _executed!.ManualItems.Select(i => new ResultRow(
            "– 需手動處理", "warn", "", Item: ItemNames.Full(i.Difference), Sql: _executed.Section(i))),
    ];

    private static int FailedNumber(IReadOnlyList<StatementResult> results) =>
        results.ToList().FindIndex(r => r.Status == StatementStatus.Failed) + 1;

    private static IReadOnlyList<SummaryPart> Counts(string done, IReadOnlyList<StatementResult> results) =>
    [
        new($"{done} {results.Count(r => r.Status == StatementStatus.Succeeded)} 條", "ok"),
        new($"失敗 {results.Count(r => r.Status == StatementStatus.Failed)}", "ng"),
        new($"未執行 {results.Count(r => r.Status == StatementStatus.NotRun)}", "muted"),
    ];

    private IReadOnlyList<ResultRow> Rows(IReadOnlyList<StatementResult> results)
    {
        var names = _executed!.AutoItems.SelectMany(i => i.Statements.Select(_ => ItemNames.Full(i.Difference))).ToList();
        return results.Select((r, i) => Row(r) with { Item = names[i] }).ToList();
    }

    private static ResultRow Row(StatementResult r) =>
        r.Status switch
        {
            StatementStatus.Succeeded => new ResultRow("✓ 成功", "ok", FirstLine(r.Text)),
            StatementStatus.Failed => new ResultRow("✕ 失敗", "ng", FirstLine(r.Text), r.Error ?? ""),
            StatementStatus.NotRun => new ResultRow("– 未執行", "muted", FirstLine(r.Text)),
            StatementStatus.RolledBack => new ResultRow("↶ 已 Rollback", "muted", FirstLine(r.Text)),
            _ => new ResultRow("↶ 已還原", "muted", FirstLine(r.Text)),
        };

    private static string FirstLine(string text)
    {
        var lines = text.Trim().Split('\n');
        return lines.Length > 1 ? lines[0].TrimEnd() + " …" : lines[0];
    }
}
