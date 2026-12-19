using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using DbSchemaManager.Desktop.Services;
using DbSchemaManager.Desktop.ViewModels;
using DbSchemaManager.Desktop.Views;
using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Git;
using DbSchemaManager.Application.Projects;
using DbSchemaManager.Infrastructure.Files;
using DbSchemaManager.Infrastructure.Files.Schemas;
using DbSchemaManager.Infrastructure.Git;
using DbSchemaManager.Infrastructure.Oracle;
using DbSchemaManager.Infrastructure.SqlServer;

namespace DbSchemaManager.Desktop;

public partial class App : Avalonia.Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            var projects = new ProjectService(new JsonSettingsStore(JsonSettingsStore.DefaultPath()), new FolderCreator());
            var passwords = new PasswordCache();
            var tester = new ConnectionTestService(
                [new SqlServerConnectionTester(), new OracleConnectionTester()], passwords);
            var folders = new YamlSchemaFolderStore();
            var git = new GitService();
            var loader = new SchemaSourceLoader(
                [new SqlServerSchemaReader(), new OracleSchemaReader()],
                folders, new GitSchemaReader(git, folders), new SchemaExportStore(), passwords);
            var compare = new CompareDependencies(new CompareService(loader), loader, git);
            window.DataContext = new MainWindowViewModel(projects, tester, compare, new DialogService(() => window));
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
