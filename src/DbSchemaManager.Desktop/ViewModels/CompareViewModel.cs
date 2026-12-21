using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Collections;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Desktop.Services;

namespace DbSchemaManager.Desktop.ViewModels;

public sealed record CompareDependencies(
    CompareService Compare, SchemaSourceLoader Loader, ICollectionStore Collections,
    CollectionSqlService Sql, PasswordCache Passwords, YamlApplyService Yaml);

/// <summary>「比對並更新」：第一步選基準與目標、第二步檢視差異並勾選、第三步收集清單。</summary>
public sealed partial class CompareViewModel : PageViewModel
{
    private readonly CompareDependencies _deps;
    private readonly Action _goHome;
    private readonly Guid? _projectId;
    private readonly ProjectSettings? _project;
    private readonly IDialogService _dialogs;
    private CollectionIdentity _identity = new(Guid.NewGuid(), "", null, null);

    /// <summary>從首頁載入、還沒比對完成的暫存清單；比對成功後還原勾選並進入第三步。</summary>
    private SavedCollection? _pending;

    public CompareViewModel(ProjectSettings? project, CompareDependencies deps, IDialogService dialogs, Action goHome)
    {
        _deps = deps;
        _goHome = goHome;
        _projectId = project?.Id;
        _project = project;
        _dialogs = dialogs;
        _baseSide = new SourceEditorViewModel("基準", "要套用的結構", project, deps.Loader, dialogs);
        _targetSide = new SourceEditorViewModel("目標", "要被更新的一方", project, deps.Loader, dialogs);
    }

    public override string Title => "比對並更新";

    [ObservableProperty] private SourceEditorViewModel _baseSide;
    [ObservableProperty] private SourceEditorViewModel _targetSide;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStep1), nameof(IsStep2), nameof(IsStep3), nameof(FillsHeight),
        nameof(IsStep1Done), nameof(IsStep2Done), nameof(IsStep3Done), nameof(StepMark1), nameof(StepMark2),
        nameof(StepMark3))]
    private int _step = 1;

    [ObservableProperty] private DiffViewModel? _diff;
    [ObservableProperty] private CollectionViewModel? _collection;
    [ObservableProperty] private string _error = "";
    [ObservableProperty] private string _notice = "";
    [ObservableProperty] private bool _isBusy;

    public bool IsStep1 => Step == 1;
    public bool IsStep2 => Step == 2;
    public bool IsStep3 => Step == 3;

    // 步驟列：到過、但不是目前的步驟顯示 ✓，可以點選回到該步
    private int _reached = 1;

    public bool IsStep1Done => Step != 1;
    public bool IsStep2Done => Step != 2 && _reached >= 2 && Diff is not null;
    public bool IsStep3Done => Step != 3 && _reached >= 3 && Diff is { HasCollected: true };
    public string StepMark1 => IsStep1Done ? "✓" : "1";
    public string StepMark2 => IsStep2Done ? "✓" : "2";
    public string StepMark3 => IsStep3Done ? "✓" : "3";

    partial void OnStepChanging(int value) => _reached = Math.Max(_reached, value);

    [RelayCommand]
    private void GoToStep(string step)
    {
        switch (step)
        {
            case "1":
                BackToSources();
                break;
            case "2" when IsStep2Done:
                BackToDiff();
                break;
            case "3" when IsStep3Done:
                GoToCollection();
                break;
        }
    }

    public override bool FillsHeight => IsStep2;

    [RelayCommand]
    private void Swap()
    {
        (BaseSide, TargetSide) = (TargetSide, BaseSide);
        BaseSide.Tag = "基準";
        TargetSide.Tag = "目標";
        Error = "";
    }

    [RelayCommand]
    private void GoHome() => _goHome();

    [RelayCommand]
    private void BackToSources()
    {
        Step = 1;
        BaseSide.RefreshPassword();
        TargetSide.RefreshPassword();
    }

    [RelayCommand]
    private void GoToCollection()
    {
        if (Diff is { HasCollected: true })
        {
            Notice = "";
            Step = 3;
        }
    }

    [RelayCommand]
    private void BackToDiff()
    {
        Notice = "";
        Step = 2;
    }

    /// <summary>
    /// 還原暫存清單的來源後重新比對，成功時還原勾選、順序與隱藏狀態並進入第三步。
    /// 需要密碼時停在第一步，等使用者輸入密碼後按「開始比對」。
    /// </summary>
    public async Task RestoreAsync(SavedCollection saved)
    {
        _identity = new CollectionIdentity(saved.Id, saved.Name, null, saved.SavedAt);
        var error = BaseSide.Apply(saved.Base) is { } b ? $"基準：{b}"
            : TargetSide.Apply(saved.Target) is { } t ? $"目標：{t}"
            : null;
        if (error is not null)
        {
            Error = $"無法載入「{saved.Name}」：{error}";
            return;
        }

        _pending = saved;
        var sources = new[] { BaseSide, TargetSide }.Select(side => side.TryBuildSource(out _)).ToList();
        if (sources.Any(s => s is null || _deps.Loader.NeedsPassword(s)))
        {
            Notice = $"載入「{saved.Name}」：請確認來源並輸入密碼後按「開始比對」。";
            return;
        }

        await StartAsync();
    }

    [RelayCommand]
    private async Task StartAsync()
    {
        Error = "";
        var baseSource = BaseSide.TryBuildSource(out var baseError);
        if (baseSource is null)
        {
            Error = $"基準：{baseError}";
            return;
        }

        var targetSource = TargetSide.TryBuildSource(out var targetError);
        if (targetSource is null)
        {
            Error = $"目標：{targetError}";
            return;
        }

        if (baseSource == targetSource)
        {
            Error = "基準與目標不能相同";
            return;
        }

        foreach (var (side, source) in new[] { (BaseSide, baseSource), (TargetSide, targetSource) })
        {
            if (_deps.Loader.NeedsPassword(source) && string.IsNullOrEmpty(side.Password))
            {
                Error = $"請輸入 {side.DisplayName} 的密碼";
                return;
            }
        }

        IsBusy = true;
        try
        {
            var result = await _deps.Compare.CompareAsync(
                baseSource, targetSource, NullIfEmpty(BaseSide.Password), NullIfEmpty(TargetSide.Password));
            var diff = new DiffViewModel(result, BaseSide.DisplayName, TargetSide.DisplayName);
            if (Collection is not null)
            {
                _identity = Collection.Identity;
            }

            var restored = false;
            Notice = "";
            if (_pending is { } saved)
            {
                var missing = diff.Restore(saved.Items);
                restored = missing == 0;
                if (missing > 0)
                {
                    Notice = $"有 {missing} 個項目在重新比對後已不存在或不能勾選，已從收集清單移出。";

                    // 與暫存的內容不同：顯示「已變更，尚未暫存」
                    _identity = _identity with { Signature = "" };
                }

                _pending = null;
            }

            Diff = diff;
            Collection = new CollectionViewModel(
                diff, _deps.Collections, _projectId, BaseSide.ToSaved()!, TargetSide.ToSaved()!, _identity, restored);
            Collection.Actions = new CollectionActionsViewModel(Collection, diff, ActionsContext(result, baseSource, targetSource));
            Step = restored || Notice.Length > 0 ? 3 : 2;
        }
        catch (PasswordRequiredException)
        {
            Error = "請輸入密碼";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Error = ex.Message;
        }
        finally
        {
            IsBusy = false;
            BaseSide.Password = "";
            TargetSide.Password = "";
            BaseSide.RefreshPassword();
            TargetSide.RefreshPassword();
        }
    }

    private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;

    /// <summary>
    /// 執行更新的連線：專案的連線與第一步手動輸入的連線中，種類和目標相同、可以執行的連線；
    /// 預設選目標的連線，目標不是資料庫時選基準的連線。
    /// </summary>
    private CollectionActionsContext ActionsContext(CompareResult result, SchemaSource baseSource, SchemaSource targetSource)
    {
        var kind = result.TargetKind;
        var targets = new List<ExecuteTarget>();
        if (_deps.Sql.CanExecute(kind))
        {
            targets.AddRange((_project?.Connections ?? []).Where(c => c.Kind == kind)
                .Select(c => new ExecuteTarget(c.Name, c.Name, c)));
            foreach (var (side, source) in new[] { (TargetSide, targetSource), (BaseSide, baseSource) })
            {
                if (side.IsTempConnection && source is DatabaseSource { Connection: var c } && c.Kind == kind
                    && targets.All(t => t.Connection.Id != c.Id))
                {
                    var name = $"{c.Host}/{c.Database}";
                    targets.Add(new ExecuteTarget($"臨時連線 {name}", name, c));
                }
            }
        }

        var preselect = new[] { targetSource, baseSource }.OfType<DatabaseSource>()
            .Select(s => targets.FirstOrDefault(t => t.Connection.Id == s.Connection.Id))
            .FirstOrDefault(t => t is not null);
        var root = _project is { YamlFolder.Length: > 0 } p
            ? Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(p.YamlFolder)) ?? p.YamlFolder
            : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        // 套用到 YAML：專案 YAML、第一步指定的其他資料夾與「指定其他資料夾...」；預設選目標的資料夾，其次是基準的資料夾
        var folders = new List<YamlFolderOption>();
        if (_project is { YamlFolder.Length: > 0 } project)
        {
            folders.Add(new($"目前專案 YAML（{project.YamlFolder}）", project.YamlFolder));
        }

        foreach (var source in new[] { targetSource, baseSource }.OfType<FolderSource>())
        {
            if (folders.All(f => f.Path != source.Path))
            {
                folders.Add(new(source.Path, source.Path));
            }
        }

        folders.Add(new("指定其他資料夾...", null));
        var yamlPreselect = new[] { targetSource, baseSource }.OfType<FolderSource>()
            .Select(s => folders.First(f => f.Path == s.Path)).FirstOrDefault() ?? folders[0];
        return new CollectionActionsContext(
            result, _deps.Sql, _deps.Passwords, _dialogs, targets, preselect, Path.Combine(root, "sql"),
            _deps.Yaml, folders, yamlPreselect, NullIfEmpty(_project?.YamlFolder ?? ""), SourceName(BaseSide),
            SourceName(TargetSide));
    }

    /// <summary>來源的名稱，與第一步「選擇來源」的名稱相同；用於 Commit Message 預設值與 SQL 預覽的說明。</summary>
    private static string SourceName(SourceEditorViewModel side) => side.SelectedType switch
    {
        SourceType.TempConnection => $"{side.TempHost}/{side.TempDatabase}",
        SourceType.OtherFolder => side.FolderPath.Trim(),
        _ => side.SelectedChoice.Label,
    };
}
