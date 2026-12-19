using CommunityToolkit.Mvvm.Input;

namespace DbSchemaManager.Desktop.ViewModels;

public sealed partial class HomeViewModel(Action startCompare) : PageViewModel
{
    public override string Title => "首頁";

    [RelayCommand]
    private void StartCompare() => startCompare();
}
