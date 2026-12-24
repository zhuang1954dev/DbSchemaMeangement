using Avalonia.Controls;
using Avalonia.Threading;
using DbSchemaManager.Desktop.ViewModels;
using DbSchemaManager.Desktop.Views;

namespace DbSchemaManager.Desktop.Tests;

/// <summary>專案 Schema 頁中寫在畫面的操作：明細視窗的開關。</summary>
public sealed class BrowseViewTests : HeadlessViewTests
{
    private Task RunAsync(Func<Window, BrowseViewModel, Task> test) => RunAsync(BrowsePage.LoadAsync, page => page, test);

    private static DetailWindow OpenDetail(Window window, BrowseViewModel page)
    {
        page.ExpandAllCommand.Execute(null);
        page.Rows.OfType<BrowseObjectRow>().First().SelectCommand.Execute(null);
        Click(window, "在新視窗開啟");
        var detail = Assert.IsType<DetailWindow>(Assert.Single(window.OwnedWindows));
        Assert.Same(page, detail.DataContext);
        return detail;
    }

    [Fact]
    public Task Detail_opens_in_one_window() => RunAsync((window, page) =>
    {
        var detail = OpenDetail(window, page);

        Click(window, "在新視窗開啟");
        Assert.Same(detail, Assert.Single(window.OwnedWindows));

        detail.Close();
        Assert.Empty(window.OwnedWindows);
        OpenDetail(window, page);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Detail_window_stays_open_when_filtering() => RunAsync((window, page) =>
    {
        var detail = OpenDetail(window, page);

        page.Search = "找不到";
        Dispatcher.UIThread.RunJobs();

        Assert.True(page.HasNoRows);
        Assert.Same(detail, Assert.Single(window.OwnedWindows));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Detail_window_closes_when_the_page_changes() => RunAsync((window, page) =>
    {
        OpenDetail(window, page);

        window.Content = null;
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(window.OwnedWindows);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Detail_window_closes_when_the_project_changes() => RunAsync(async (window, page) =>
    {
        OpenDetail(window, page);

        window.Content = await BrowsePage.LoadAsync();
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(window.OwnedWindows);
    });
}
