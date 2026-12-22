using DbSchemaManager.Application.Browse;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using DbSchemaManager.Desktop.Services;
using DbSchemaManager.Desktop.ViewModels;
using DbSchemaManager.Desktop.Views;
using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Collections;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Projects;
using DbSchemaManager.Application.Sql;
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
            var projects = new ProjectService(new JsonSettingsStore(JsonSettingsStore.DefaultPath()), new FolderCreator());
            TextScale.Apply(Resources, projects.TextSize);
            var window = new MainWindow();
            var passwords = new PasswordCache();
            var tester = new ConnectionTestService(
                [new SqlServerConnectionTester(), new OracleConnectionTester()], passwords);
            var folders = new YamlSchemaFolderStore();
            var git = new GitService();
            var loader = new SchemaSourceLoader(
                [new SqlServerSchemaReader(), new OracleSchemaReader()],
                folders, passwords);
            var compare = new CompareDependencies(
                new CompareService(loader), loader,
                new JsonCollectionStore(JsonCollectionStore.DefaultRoot()),
                new CollectionSqlService(
                    [new SqlServerSqlGenerator(), new OracleSqlGenerator()],
                    [new SqlServerSqlExecutor()], [new OracleSqlExecutor()], new SqlFileWriter()),
                passwords,
                new YamlApplyService(folders, git));
            var main = new MainWindowViewModel(
                projects, tester, compare, folders, new BaselineYamlService(loader, folders), git, new DialogService(() => window));
            main.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainWindowViewModel.TextSize))
                {
                    TextScale.Apply(Resources, main.TextSize);
                }
            };
            window.DataContext = main;
            desktop.MainWindow = window;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
