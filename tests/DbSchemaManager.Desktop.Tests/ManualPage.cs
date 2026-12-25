using DbSchemaManager.Application.Collections;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Desktop.ViewModels;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;
using DbSchemaManager.Infrastructure.SqlServer;

namespace DbSchemaManager.Desktop.Tests;

/// <summary>
/// 目標是 SQL Server 的比對結果，含有需手動處理的項目：Customer.Id 的描述與 IDENTITY 都不同、新增 Email、
/// Order.IX_Date 的排序不同、OrderDetail.Amount 的運算式不同、EventLog.RowVer 的型別無法轉換。
/// </summary>
internal sealed class ManualPage
{
    private static readonly ColumnType Int = new("int", GenericType.Int);
    private static readonly ConnectionSettings Connection = new() { Name = "ERP", Kind = DatabaseKind.SqlServer, Host = "h", Database = "erp" };

    /// <param name="targetIsYaml">目標是同種類的 YAML 資料夾：不標示需手動處理。</param>
    public ManualPage(bool targetIsYaml = false)
    {
        var date = new Column("OrderDate", new ColumnType("date", GenericType.Date), false);
        var amount = new Column("Amount", Int, true, Computed: new ComputedColumn("([Qty]*(3))"));
        var baseSchema = new DatabaseSchema(DatabaseKind.SqlServer,
        [
            new("dbo.Customer",
                [new("Id", Int, false, "客戶編號", new Identity(1, 1)), new("Email", new("nvarchar", GenericType.String, 200, Unicode: true), true)]),
            new("dbo.EventLog", [new("RowVer", new("timestamp", GenericType.Other), true)]),
            new("dbo.Order", [date], Indexes: [new("IX_Date", ["OrderDate"], false, ["OrderDate"])]),
            new("dbo.OrderDetail", [new("Qty", Int, false), amount]),
        ]);
        var target = new DatabaseSchema(DatabaseKind.SqlServer,
        [
            new("dbo.Customer", [new("Id", Int, false, "編號")]),
            new("dbo.EventLog", [new("RowVer", new("xml", GenericType.Other), true)]),
            new("dbo.Order", [date], Indexes: [new("IX_Date", ["OrderDate"], false)]),
            new("dbo.OrderDetail", [new("Qty", Int, false), amount with { Computed = new ComputedColumn("([Qty]*(2))") }]),
        ]);
        var differences = SchemaComparer.Compare(baseSchema, target, targetIsYaml ? null : DatabaseKind.SqlServer)
            .Select(d => d is { ChildName: "RowVer" } ? d with { Restriction = DifferenceRestriction.NotConvertible } : d)
            .ToList();
        _compare = new CompareResult(differences, false, DatabaseKind.SqlServer, DatabaseKind.SqlServer, baseSchema, target);
        Diff = new DiffViewModel(_compare, "開發", "正式");
        _passwords.Set(Connection.Id, "pw");
        Dialogs.Execute = dialog =>
        {
            dialog.ConfirmText = "ERP";
            return dialog.CanExecute;
        };
        Collection = CreateCollection(false);
    }

    private readonly CompareResult _compare;
    private readonly PasswordCache _passwords = new();

    public DiffViewModel Diff { get; }
    public CollectionViewModel Collection { get; private set; }
    public CollectionActionsViewModel Actions => Collection.Actions!;
    public FakeDialogs Dialogs { get; } = new();
    public FakeFileWriter Files { get; } = new();
    public FakeRun? Run { get; private set; }

    /// <summary>依名稱（例如 <c>Id（IDENTITY）</c>）與順序勾選並暫存。</summary>
    public ManualPage Collect(params string[] names)
    {
        foreach (var name in names)
        {
            Diff.Selection.Set(Diff.Selection.Items.Single(i => ItemNames.NameOf(i.Difference) == name), true);
        }

        Diff.RefreshStates();
        Collection.SaveCommand.Execute(null);
        return this;
    }

    /// <summary>重新載入目前的暫存清單。</summary>
    public int Reload()
    {
        var missing = Diff.Restore(Diff.Selection.Selected.Select(i => i.Key).ToList());
        Collection = CreateCollection(true);
        return missing;
    }

    private CollectionViewModel CreateCollection(bool restored)
    {
        var source = new SavedSource { Type = SourceType.OtherFolder, Path = "/x" };
        var collection = new CollectionViewModel(Diff, new FakeCollections(), null, source, source,
            new CollectionIdentity(Guid.NewGuid(), "", null, DateTimeOffset.Now), restored);
        var target = new ExecuteTarget("ERP", "ERP", Connection);
        var folder = new YamlFolderOption("x", "/x");
        collection.Actions = new CollectionActionsViewModel(collection, Diff, new CollectionActionsContext(
            _compare,
            new CollectionSqlService([new SqlServerSqlGenerator()],
                [new FakeExecutor(DatabaseKind.SqlServer, s => Run = new FakeRun(s))], [], Files),
            _passwords, Dialogs, [target], target, "/sql", new YamlApplyService(new FakeFolders(), new FakeGit()),
            [folder], folder, null, "開發", "正式"));
        return collection;
    }
}
