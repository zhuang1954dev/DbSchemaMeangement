using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DbSchemaManager.Desktop.Services;
using DbSchemaManager.Desktop.Views;

namespace DbSchemaManager.Desktop.Tests;

/// <summary>比對頁中寫在畫面的操作：明細視窗的開關與收集清單的拖曳排序。以 headless 模式顯示，不開視窗。</summary>
public sealed class CompareViewTests : IDisposable
{
    private readonly HeadlessUnitTestSession _session = HeadlessUnitTestSession.StartNew(typeof(TestApp));

    public void Dispose() => _session.Dispose();

    public static class TestApp
    {
        public static AppBuilder BuildAvaloniaApp() =>
            AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }

    private Task RunAsync(Func<Window, ComparePage, Task> test) => _session.Dispatch(async () =>
    {
        TextScale.Apply(Avalonia.Application.Current!.Resources, 100);
        var page = new ComparePage();
        await page.CompareAsync();
        var window = new Window { Width = 1200, Height = 900, Content = page.Page };
        window.Show();
        await test(window, page);
        window.Close();
        return true;
    }, CancellationToken.None);

    private static void Click(Window window, string content)
    {
        window.UpdateLayout();
        var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && Equals(b.Content, content));
        var point = Center(button, window);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static Point Center(Visual visual, Window window) =>
        visual.TranslatePoint(new Point(visual.Bounds.Width / 2, visual.Bounds.Height / 2), window)!.Value;

    private static DetailWindow OpenDetail(Window window, ComparePage page)
    {
        page.Diff.ExpandAllCommand.Execute(null);
        page.Diff.Rows.OfType<ViewModels.ObjectRow>().First().SelectCommand.Execute(null);
        Click(window, "在新視窗開啟");
        var detail = Assert.IsType<DetailWindow>(Assert.Single(window.OwnedWindows));
        Assert.Same(page.Diff, detail.DataContext);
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
    public Task Detail_window_closes_when_leaving_the_step() => RunAsync((window, page) =>
    {
        OpenDetail(window, page);
        Click(window, "← 重新選擇來源");
        Assert.True(page.Page.IsStep1);
        Assert.Empty(window.OwnedWindows);

        page.Page.GoToStepCommand.Execute("2");
        Dispatcher.UIThread.RunJobs();
        OpenDetail(window, page);
        page.Diff.SelectVisibleCommand.Execute(null);
        Click(window, "下一步：收集清單與執行 →");
        Assert.True(page.Page.IsStep3);
        Assert.Empty(window.OwnedWindows);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Detail_window_closes_when_compared_again() => RunAsync(async (window, page) =>
    {
        OpenDetail(window, page);

        await page.CompareAsync();
        Dispatcher.UIThread.RunJobs();

        Assert.True(page.Page.IsStep2);
        Assert.Empty(window.OwnedWindows);
        OpenDetail(window, page);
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

    [Theory]
    [InlineData(0, 2, "dbo.B dbo.C dbo.A")]
    [InlineData(2, 0, "dbo.C dbo.A dbo.B")]
    public Task Dragging_the_handle_moves_the_row(int from, int to, string expected) => RunAsync(async (window, page) =>
    {
        await page.CollectAsync("dbo.A", "dbo.B", "dbo.C");
        window.UpdateLayout();
        Assert.Equal(["dbo.A", "dbo.B", "dbo.C"], page.CollectedNames);
        var rows = window.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("order-row")).ToList();
        var handle = rows[from].GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "⠿");

        window.MouseDown(Center(handle, window), MouseButton.Left);
        window.MouseMove(Center(rows[to], window) + new Point(5, 0), RawInputModifiers.LeftMouseButton);
        window.MouseMove(Center(rows[to], window), RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([rows[to]], rows.Where(r => r.Classes.Contains("over")));
        window.MouseUp(Center(rows[to], window), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(expected.Split(' '), page.CollectedNames);
        Assert.False(page.Actions.CanAct);
    });
}
