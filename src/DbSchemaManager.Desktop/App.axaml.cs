using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using DbSchemaManager.Desktop.Services;
using DbSchemaManager.Desktop.ViewModels;
using DbSchemaManager.Desktop.Views;
using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Projects;
using DbSchemaManager.Infrastructure.Files;
using DbSchemaManager.Infrastructure.Files.Schemas;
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
            var exports = new SchemaExportStore();
            var loader = new SchemaSourceLoader(
                [new SqlServerSchemaReader(), new OracleSchemaReader()],
                folders, exports, passwords);
            var compare = new CompareDependencies(
                new CompareService(loader), loader, new ExportService(loader, exports),
                new JsonCollectionStore(JsonCollectionStore.DefaultRoot()));
            window.DataContext = new MainWindowViewModel(projects, tester, compare, folders, new DialogService(() => window));
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
