using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Git;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Desktop.Services;

namespace DbSchemaManager.Desktop.ViewModels;

public sealed record CompareDependencies(CompareService Compare, SchemaSourceLoader Loader, IGitService Git);

/// <summary>「比對並更新」：第一步選基準與目標、第二步檢視差異並勾選。</summary>
public sealed partial class CompareViewModel : PageViewModel
{
    private readonly CompareDependencies _deps;
    private readonly Action _goHome;

    public CompareViewModel(ProjectSettings? project, CompareDependencies deps, IDialogService dialogs, Action goHome)
    {
        _deps = deps;
        _goHome = goHome;
        _baseSide = new SourceEditorViewModel("基準", "要套用的結構", project, deps.Loader, deps.Git, dialogs);
        _targetSide = new SourceEditorViewModel("目標", "要被更新的一方", project, deps.Loader, deps.Git, dialogs);
    }

    public override string Title => "比對並更新";

    [ObservableProperty] private SourceEditorViewModel _baseSide;
    [ObservableProperty] private SourceEditorViewModel _targetSide;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStep1), nameof(IsStep2), nameof(FillsHeight))]
    private int _step = 1;

    [ObservableProperty] private DiffViewModel? _diff;
    [ObservableProperty] private string _error = "";
    [ObservableProperty] private bool _isBusy;

    public bool IsStep1 => Step == 1;
    public bool IsStep2 => Step == 2;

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
            Diff = new DiffViewModel(result, BaseSide.DisplayName, TargetSide.DisplayName);
            Step = 2;
        }
        catch (WrongPasswordException)
        {
            Error = "匯出檔密碼錯誤，不能比對";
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
}
