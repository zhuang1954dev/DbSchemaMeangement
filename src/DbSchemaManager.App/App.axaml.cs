using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using DbSchemaManager.App.Services;
using DbSchemaManager.App.ViewModels;
using DbSchemaManager.App.Views;
using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Projects;
using DbSchemaManager.Infrastructure.Files;
using DbSchemaManager.Infrastructure.Oracle;
using DbSchemaManager.Infrastructure.SqlServer;

namespace DbSchemaManager.App;

public partial class App : Avalonia.Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            var projects = new ProjectService(new JsonSettingsStore(JsonSettingsStore.DefaultPath()));
            var tester = new ConnectionTestService(
                [new SqlServerConnectionTester(), new OracleConnectionTester()], new PasswordCache());
            window.DataContext = new MainWindowViewModel(projects, tester, new DialogService(() => window));
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
