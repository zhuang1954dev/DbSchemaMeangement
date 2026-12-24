using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DbSchemaManager.Desktop.Services;

namespace DbSchemaManager.Desktop.Tests;

/// <summary>以 headless 模式顯示畫面的測試，不開視窗。Avalonia 一次只能有一個應用程式，所以這些測試不同時執行。</summary>
[Collection("Headless")]
public abstract class HeadlessViewTests : IDisposable
{
    private readonly HeadlessUnitTestSession _session = HeadlessUnitTestSession.StartNew(typeof(TestApp));

    public void Dispose() => _session.Dispose();

    public static class TestApp
    {
        public static AppBuilder BuildAvaloniaApp() =>
            AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }

    /// <summary>在視窗中顯示 <paramref name="load"/> 取得的頁面後執行 <paramref name="test"/>。</summary>
    protected Task RunAsync<TPage>(Func<Task<TPage>> load, Func<TPage, object> content, Func<Window, TPage, Task> test) =>
        _session.Dispatch(async () =>
        {
            TextScale.Apply(Avalonia.Application.Current!.Resources, 100);
            var page = await load();
            var window = new Window { Width = 1200, Height = 900, Content = content(page) };
            window.Show();
            await test(window, page);
            window.Close();
            return true;
        }, CancellationToken.None);

    protected static void Click(Window window, string content)
    {
        window.UpdateLayout();
        var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && Equals(b.Content, content));
        var point = Center(button, window);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    protected static Point Center(Visual visual, Window window) =>
        visual.TranslatePoint(new Point(visual.Bounds.Width / 2, visual.Bounds.Height / 2), window)!.Value;
}
