using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Collections;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Git;
using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Desktop.Services;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;

namespace DbSchemaManager.Desktop.ViewModels;

public sealed record CollectionActionsContext(
    CompareResult Compare,
    CollectionSqlService Sql,
    PasswordCache Passwords,
    IDialogService Dialogs,
    ExecuteTarget? Target,
    string? ExecuteBlockedReason,
    string SqlFolder,
    YamlApplyService Yaml,
    IReadOnlyList<YamlFolderOption> YamlFolders,
    YamlFolderOption YamlPreselect,
    string? ProjectYamlFolder,
    string BaseName,
    string TargetName);

/// <summary>比對第三步的警告、對收集清單執行的四個功能與 SQL 預覽視窗；執行結果在 <see cref="ExecutionResultViewModel"/>。</summary>
public sealed partial class CollectionActionsViewModel : ObservableObject
{
    private readonly CollectionViewModel _collection;
    private readonly DiffViewModel _diff;
    private readonly CollectionActionsContext _context;
    private readonly DatabaseKind _previewKind;

    public CollectionActionsViewModel(CollectionViewModel collection, DiffViewModel diff, CollectionActionsContext context)
    {
        _collection = collection;
        _diff = diff;
        _context = context;
        Result = new ExecutionResultViewModel(context.Dialogs.CopyAsync);
        _previewKind = context.Sql.CanGenerate(context.Compare.TargetKind)
            ? context.Compare.TargetKind
            : context.Sql.GeneratorKinds[0];
        if (context.ProjectYamlFolder is not { } projectYaml)
        {
            CommitBlockedReason = "沒有選擇專案，不能 Commit";
        }
        else if (context.Yaml.RepositoryRoot(projectYaml) is not { } root)
        {
            CommitBlockedReason = "專案 YAML 資料夾不在 git repo 內，不能 Commit";
        }
        else
        {
            var relative = Path.GetRelativePath(root, projectYaml);
            _repositoryLabel = $"{root}（YAML：{relative}）";
        }

        collection.StateChanged += Refresh;
        Result.Completed += Refresh;
        Refresh();
    }

    private readonly string? _repositoryLabel;

    /// <summary>不能 Commit 的原因，顯示在 Commit 卡片的說明；可以 Commit 時為 null。</summary>
    public string? CommitBlockedReason { get; }

    public string CommitDescription => CommitBlockedReason ?? "套用到專案 YAML 並 commit 到 Git";

    /// <summary>執行更新卡片的說明；不能執行更新時是原因。</summary>
    public string ExecuteDescription => _context.ExecuteBlockedReason ?? "依清單順序執行到目標資料庫；失敗時可還原到執行前狀態";

    public ExecutionResultViewModel Result { get; }

    [ObservableProperty] private bool _canGitCommit;

    [ObservableProperty] private IReadOnlyList<CollectionWarningGroup> _warnings = [];
    [ObservableProperty] private bool _canPreview;
    [ObservableProperty] private bool _needsSave;
    [ObservableProperty] private bool _canAct;

    /// <summary>清單只有需手動處理的項目時，沒有可以執行的語句。</summary>
    [ObservableProperty] private bool _canExecute;
    [ObservableProperty] private bool _isBusy;

    public bool HasWarnings => Warnings.Count > 0;

    public string WarningCount => $"{Warnings.Count} 個物件";

    partial void OnWarningsChanged(IReadOnlyList<CollectionWarningGroup> value)
    {
        OnPropertyChanged(nameof(HasWarnings));
        OnPropertyChanged(nameof(WarningCount));
    }

    private IReadOnlyList<SchemaDifference> Items => _diff.Selection.Selected.Select(i => i.Difference).ToList();

    private CollectionSql Generate(DatabaseKind kind) => _context.Sql.Generate(kind, Items, _context.Compare);

    private void Refresh()
    {
        var sql = Generate(_previewKind);
        CanPreview = _collection.Count > 0;
        Warnings = CollectionSqlService.Warnings(sql.Items);
        NeedsSave = _collection.IsDirty;
        CanAct = !_collection.IsDirty && _collection.Count > 0 && !IsBusy && !Result.IsPending;
        CanExecute = CanAct && _context.Target is not null && sql.AutoItems.Count > 0;
        CanGitCommit = CanAct && CommitBlockedReason is null;
    }

    [RelayCommand]
    private Task ApplyToYamlAsync() =>
        RunYamlAsync(false, _context.YamlFolders, _context.YamlPreselect);

    [RelayCommand]
    private Task GitCommitAsync() =>
        CommitBlockedReason is null
            ? RunYamlAsync(true, [new(_repositoryLabel!, _context.ProjectYamlFolder)], new(_repositoryLabel!, _context.ProjectYamlFolder))
            : Task.CompletedTask;

    private async Task RunYamlAsync(bool commit, IReadOnlyList<YamlFolderOption> folders, YamlFolderOption preselect)
    {
        if (!CanAct)
        {
            return;
        }

        var items = Items;
        var dialog = new YamlApplyDialogViewModel(
            commit, items.Select(d => (d.ObjectKind, d.ObjectName)).Distinct().Count(),
            folders, folders.FirstOrDefault(f => f == preselect) ?? folders[0],
            $"依比對結果更新 schema（{_context.BaseName}）",
            (folder, kept) => _context.Yaml.Plan(folder, items, _context.Compare, kept), _context.Yaml.Paths, _context.Dialogs);
        if (!await _context.Dialogs.ShowYamlApplyAsync(dialog) || dialog.Plan is not { Error: null } plan)
        {
            return;
        }

        Result.Start(commit ? "Commit 結果" : "套用到 YAML 結果");
        try
        {
            var summary = plan.Files.Count > 0 ? new List<SummaryPart> { new($"完成 {plan.Files.Count}", "ok") } : [];
            if (commit)
            {
                var result = _context.Yaml.ApplyAndCommit(plan, dialog.Message.Trim());
                summary.Add(result.Hash is { } hash
                    ? new($"commit {hash[..Math.Min(7, hash.Length)]}", "muted")
                    : new("沒有異動，未建立 commit", "muted"));
            }
            else
            {
                _context.Yaml.Apply(plan);
                if (plan.Files.Count == 0)
                {
                    summary.Add(new("沒有異動的檔案", "muted"));
                }
            }

            Result.ShowFiles(summary, plan.Files.Select(f => f.Path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or GitCommandException
            or NotInGitRepositoryException or InvalidOperationException)
        {
            Result.ShowError("失敗", commit ? $"無法套用並 Commit：{ex.Message}" : $"無法寫入 YAML 資料夾：{ex.Message}");
        }
    }

    partial void OnIsBusyChanged(bool value) => Refresh();

    [RelayCommand]
    private Task OpenPreviewAsync() => CanPreview
        ? _context.Dialogs.ShowSqlPreviewAsync(new SqlPreviewDialogViewModel(
            Generate(_previewKind), _context.TargetName, _context.Dialogs.CopyAsync))
        : Task.CompletedTask;

    /// <summary>複製收集清單中一個需手動處理的項目的 SQL。</summary>
    [RelayCommand]
    private Task CopyManualAsync(CollectionRowViewModel row)
    {
        var sql = Generate(_previewKind);
        return _context.Dialogs.CopyAsync(sql.Section(sql.Items.First(i => DiffItem.KeyOf(i.Difference) == row.Item.Key)));
    }

    [RelayCommand]
    private async Task GenerateSqlFileAsync()
    {
        if (!CanAct)
        {
            return;
        }

        var dialog = new SqlFileDialogViewModel(
            _context.Sql.GeneratorKinds, _previewKind, _context.SqlFolder, DateTime.Today, Generate);
        if (!await _context.Dialogs.ShowSqlFileAsync(dialog))
        {
            return;
        }

        Result.Start("產生 SQL 檔案 結果");
        try
        {
            IReadOnlyList<string> paths =
            [
                .. _context.Sql.Save(dialog.Files, dialog.OutputFolder),
                .. _context.Sql.Save(dialog.ManualFiles, dialog.ManualFolder.Trim()),
            ];
            Result.ShowFiles([new($"完成 {paths.Count}", "ok")], paths);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Result.ShowError("失敗", $"無法寫入 SQL 檔案：{ex.Message}");
        }
    }

    [RelayCommand]
    private async Task ExecuteAsync()
    {
        if (!CanExecute || _context.Target is not { } target)
        {
            return;
        }

        var sql = Generate(_previewKind);
        var dialog = new ExecuteDialogViewModel(
            target, _context.Sql, sql, _context.Passwords);
        if (!await _context.Dialogs.ShowExecuteAsync(dialog))
        {
            return;
        }

        var password = dialog.EffectivePassword;
        var connection = target.Connection;
        Result.Start($"執行更新結果（{target.Label}，{(dialog.UsesTransaction ? "交易模式" : "還原腳本模式")}）");
        IsBusy = true;
        try
        {
            if (dialog.UsesTransaction)
            {
                var run = await _context.Passwords.UseAsync(connection.Id, password,
                    p => _context.Sql.ExecuteInTransactionAsync(connection, p, sql.Statements, CancellationToken.None));
                Result.Show(run, sql);
            }
            else
            {
                var run = await _context.Passwords.UseAsync(connection.Id, password,
                    p => _context.Sql.ExecuteWithRestoreAsync(connection, p, sql.Statements, CancellationToken.None));
                Result.Show(run, sql);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Result.ShowError("無法執行", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
