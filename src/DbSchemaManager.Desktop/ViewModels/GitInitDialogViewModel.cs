using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Git;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>「git init 並 commit」視窗：確認 Commit Message 後在 YAML 資料夾建立 repo 並 commit；失敗時視窗不關閉並顯示錯誤。</summary>
public sealed partial class GitInitDialogViewModel : ObservableObject
{
    private readonly IGitService _git;
    private readonly string _folder;

    public GitInitDialogViewModel(IGitService git, string folder)
    {
        _git = git;
        _folder = folder;
        Description = $"在 {folder} 執行 git init，並 commit 資料夾內所有檔案。";
    }

    /// <summary>完成後通知視窗關閉。</summary>
    public event Action? Done;

    public string Description { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRun))]
    private string _message = "建立 schema YAML";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string _error = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRun))]
    private bool _isBusy;

    public bool HasError => Error.Length > 0;

    public bool CanRun => !string.IsNullOrWhiteSpace(Message) && !IsBusy;

    [RelayCommand]
    private async Task RunAsync()
    {
        if (!CanRun)
        {
            return;
        }

        IsBusy = true;
        Error = "";
        try
        {
            var message = Message.Trim();
            await Task.Run(() => _git.InitAndCommit(_folder, message));
            Done?.Invoke();
        }
        catch (Exception ex) when (ex is GitCommandException or InvalidOperationException or IOException)
        {
            Error = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
