using DbSchemaManager.Application.Collections;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Desktop.ViewModels;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Desktop.Tests;

/// <summary>
/// 比對兩個 YAML 資料夾的比對頁：基準多了 table A、B、C，目標的 table D 多了一個 index。
/// 專案有一個與目標同種類的連線 ERP；<c>databaseTarget</c> 為 true 時目標改為這個連線，內容與目標資料夾相同。
/// </summary>
internal sealed class ComparePage
{
    public const string BaseFolder = "/base";
    public const string TargetFolder = "/target";

    private static readonly ConnectionSettings Template = new() { Name = "ERP", Host = "h", Database = "erp" };

    public ComparePage(DatabaseKind kind = DatabaseKind.SqlServer, string projectYaml = "",
        Func<IReadOnlyList<SqlStatement>, FakeRun>? start = null, bool databaseTarget = false)
    {
        var d = new Table("dbo.D", []);
        Folders.Schemas[BaseFolder] = new DatabaseSchema(kind, [new("dbo.A", []), new("dbo.B", []), new("dbo.C", []), d]);
        Folders.Schemas[TargetFolder] = new DatabaseSchema(kind, [d with { Indexes = [new TableIndex("IX_Old", ["Id"], false)] }]);
        var connection = Template with { Kind = kind };
        var executor = new FakeExecutor(kind, statements => Run = (start ?? (s => new FakeRun(s)))(statements));
        var passwords = new PasswordCache();
        passwords.Set(connection.Id, "pw");
        var loader = new SchemaSourceLoader([new FakeReader(kind, Folders.Schemas[TargetFolder])], Folders, passwords);
        Page = new CompareViewModel(
            new ProjectSettings { Name = "P", YamlFolder = projectYaml, Connections = [connection] },
            new CompareDependencies(new CompareService(loader), loader, new FakeCollections(),
                new CollectionSqlService([new FakeGenerator(kind)],
                    kind == DatabaseKind.SqlServer ? [executor] : [], kind == DatabaseKind.SqlServer ? [] : [executor], Files),
                passwords, new YamlApplyService(Folders, Git)),
            Dialogs, () => { });
        SelectFolder(Page.BaseSide, BaseFolder);
        if (!databaseTarget)
        {
            SelectFolder(Page.TargetSide, TargetFolder);
        }

        Dialogs.Execute = dialog =>
        {
            dialog.ConfirmText = "ERP";
            return dialog.CanExecute;
        };
    }

    public CompareViewModel Page { get; }

    public FakeFolders Folders { get; } = new();
    public FakeFileWriter Files { get; } = new();
    public FakeGit Git { get; } = new();
    public FakeDialogs Dialogs { get; } = new();

    /// <summary>最近一次執行更新。</summary>
    public FakeRun? Run { get; private set; }

    public DiffViewModel Diff => Page.Diff!;
    public CollectionViewModel Collection => Page.Collection!;
    public CollectionActionsViewModel Actions => Collection.Actions!;

    public IEnumerable<string> CollectedNames => Collection.Rows.Select(r => r.Name);

    public Task CompareAsync() => Page.StartCommand.ExecuteAsync(null);

    /// <summary>比對後收集 <paramref name="tables"/>，進入第三步並暫存。</summary>
    public async Task<ComparePage> CollectAsync(params string[] tables)
    {
        await CompareAsync();
        foreach (var name in tables)
        {
            Diff.Selection.Set(Diff.Selection.Items.Single(i => i.Difference.ObjectName == name), true);
        }

        Diff.RefreshStates();
        Page.GoToCollectionCommand.Execute(null);
        Collection.SaveCommand.Execute(null);
        return this;
    }

    private static void SelectFolder(SourceEditorViewModel side, string path)
    {
        side.SelectedCategory = side.Categories.Single(c => !c.IsDatabase);
        side.SelectedChoice = side.Choices.Single(c => c.Type == SourceType.OtherFolder);
        side.FolderPath = path;
    }
}
