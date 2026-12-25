using DbSchemaManager.Application.Browse;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Desktop.ViewModels;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Desktop.Tests;

public class PackageAndSequenceTests
{
    private static readonly string[] Kinds = ["Sequence", "Table", "View", "Procedure", "Function", "Package", "Trigger", "Type"];

    private static readonly DatabaseSchema Base = new(DatabaseKind.Oracle,
        Tables: [new("ORDERS", [new("ID", new("NUMBER", GenericType.Decimal), true)])],
        Triggers: [new("TRG_ORDER", "CREATE OR REPLACE TRIGGER TRG_ORDER")],
        Packages: [new("PKG_ORDER", "CREATE OR REPLACE PACKAGE PKG_ORDER AS\nEND;")],
        Sequences: [new("SEQ_ORDER", "CREATE SEQUENCE \"SEQ_ORDER\" MINVALUE 1")]);

    private static readonly DatabaseSchema Target = new(DatabaseKind.Oracle, Sequences: [new("SEQ_OLD", "CREATE SEQUENCE \"SEQ_OLD\" MINVALUE 1")]);

    private static DiffViewModel Page(DatabaseKind? output)
    {
        var page = new DiffViewModel(
            new CompareResult(SchemaComparer.Compare(Base, Target, output), false, DatabaseKind.Oracle, DatabaseKind.Oracle, Base, Target), "開發", "正式");
        page.ExpandAllCommand.Execute(null);
        return page;
    }

    [Fact]
    public void Tree_filter_and_select_all_follow_the_same_order()
    {
        var page = Page(DatabaseKind.Oracle);

        Assert.Equal(["全部物件", .. Kinds], page.ObjectFilters.Select(f => f.Label));
        Assert.Equal(["Sequence", "Table", "Package", "Trigger"], page.Rows.OfType<FolderRow>().Select(r => r.Title));
        page.SelectVisibleCommand.Execute(null);
        Assert.Equal(["SEQ_ORDER", "ORDERS", "PKG_ORDER", "TRG_ORDER"], page.Selection.Selected.Select(i => i.Difference.ObjectName));
        Assert.All(page.Selection.Selected, i => Assert.Equal(("—", "—"), (ItemNames.TypeOf(i.Difference), ItemNames.NameOf(i.Difference))));

        page.SelectedObject = page.ObjectFilters.Single(f => f.Label == "Package");
        Assert.Equal(["PKG_ORDER"], page.Rows.OfType<ObjectRow>().Select(r => r.Name));
    }

    [Theory]
    [InlineData(null, "需手動處理", null, "需手動處理：工具不會刪除 sequence，請自行刪除 sequences/SEQ_OLD.yaml。")]
    [InlineData(DatabaseKind.Oracle, null, "不支援 DROP", "目標有、基準沒有的 sequence：不支援 DROP SEQUENCE，不會產生 SQL")]
    public void Extra_sequence_explains_why_it_cannot_be_selected(DatabaseKind? output, string? manualTag, string? blockedTag, string description)
    {
        var page = Page(output);
        var row = page.Rows.OfType<ObjectRow>().Single(r => r.Name == "SEQ_OLD");

        row.SelectCommand.Execute(null);

        Assert.Equal((manualTag, blockedTag, false), (row.ManualTag, row.BlockedTag, row.IsPickable));
        Assert.Equal(("Sequence  SEQ_OLD", description), (page.Detail!.Title, page.Detail.Description));
    }

    [Fact]
    public void Browse_lists_the_same_order()
    {
        Assert.Equal(
            [SchemaObjectKind.Sequence, SchemaObjectKind.Table, SchemaObjectKind.Package, SchemaObjectKind.Trigger],
            SchemaBrowser.Objects(Base).Select(o => o.Kind));
    }
}
