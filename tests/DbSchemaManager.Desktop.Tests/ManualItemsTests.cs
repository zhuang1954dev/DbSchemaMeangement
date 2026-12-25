using DbSchemaManager.Desktop.ViewModels;

namespace DbSchemaManager.Desktop.Tests;

/// <summary>需手動處理的項目在第二步的標示，以及第三步的分區、存檔與執行。</summary>
public class ManualItemsTests
{
    private static readonly string[] All = ["IX_Date", "Id（描述）", "Amount", "Email", "Id（IDENTITY）"];

    private readonly ManualPage _page = new();

    private ItemRow Row(string name) => _page.Diff.Rows.OfType<ItemRow>().Single(r => r.Name == name);

    private void Expand()
    {
        _page.Diff.ExpandAllCommand.Execute(null);
        foreach (var name in _page.Diff.Rows.OfType<ObjectRow>().Select(r => r.Name).ToList())
        {
            _page.Diff.Rows.OfType<ObjectRow>().Single(r => r.Name == name).ToggleCommand.Execute(null);
        }
    }

    private string[] Zones() =>
        _page.Collection.Zones.Select(z => $"{z.Heading} {string.Join(',', z.Rows.Select(r => r.Number + r.ItemName))}").ToArray();

    [Fact]
    public void Split_column_is_one_row_with_both_hints()
    {
        Expand();
        var id = Row("Id");

        Assert.Equal("描述：編號 → 客戶編號；IDENTITY：無 → (1,1)", id.Hint);
        Assert.Equal("部分需手動處理", id.ManualTag);
        Assert.Equal("2", _page.Diff.Rows.OfType<ObjectRow>().Single(r => r.Name == "Customer").Count);
        Assert.Equal((1, 0, 4), (_page.Diff.AddedCount, _page.Diff.RemovedCount, _page.Diff.ModifiedCount));
        Assert.Equal((3, 1), (_page.Diff.ManualCount, _page.Diff.BlockedCount));

        id.SelectCommand.Execute(null);
        Assert.Equal(
            "部分需手動處理：描述由工具執行；IDENTITY 不同，要在 SSMS 重建 table，勾選後可在第三步取得 SQL 或操作步驟。",
            _page.Diff.Detail!.Description);
        Assert.Contains(_page.Diff.Detail.Rows!, r => (r.Name, r.Base, r.Target) == ("IDENTITY", "(1,1)", "無"));
        Assert.Contains(_page.Diff.Detail.Rows!, r => r.Name == "描述");
    }

    [Fact]
    public void Checking_a_split_column_collects_both_parts()
    {
        Expand();
        var id = Row("Id");

        id.CheckState = true;
        Assert.Equal(["Id（描述）", "Id（IDENTITY）"], _page.Collection.Rows.Select(r => r.ItemName));

        _page.Collection.RemoveCommand.Execute(_page.Collection.Rows.Last());
        Assert.Null(id.CheckState);

        id.CheckState = true;
        Assert.True(id.CheckState);
        id.CheckState = false;
        Assert.True(_page.Collection.IsEmpty);
    }

    [Fact]
    public void Searching_one_part_shows_the_whole_row()
    {
        _page.Diff.Search = "IDENTITY";
        Expand();

        Assert.Equal(2, Row("Id").Items.Count);
        Assert.Single(_page.Diff.Rows.OfType<ItemRow>());
    }

    [Fact]
    public void Manual_and_blocked_items_have_different_tags()
    {
        Expand();

        Assert.Equal(("需手動處理", true, false), (Row("IX_Date").ManualTag, Row("IX_Date").IsPickable, Row("IX_Date").IsBlocked));
        Assert.Equal((null, false, "無法轉換"), (Row("RowVer").ManualTag, Row("RowVer").IsPickable, Row("RowVer").BlockedTag));
        Row("IX_Date").SelectCommand.Execute(null);
        Assert.StartsWith("需手動處理：排序不同", _page.Diff.Detail!.Description);
        Assert.EndsWith("。工具不會執行，勾選後可在第三步取得 SQL 或操作步驟。", _page.Diff.Detail.Description);
    }

    [Fact]
    public void Collection_is_split_and_moves_only_inside_a_zone()
    {
        _page.Collect(All);
        Assert.Equal(["由工具執行（2） 1Id（描述）,2Email", "需手動處理（3） 1IX_Date,2Amount,3Id（IDENTITY）"], Zones());
        Assert.Equal(["Table dbo.Customer 欄位", "Table dbo.Customer 欄位", "Table dbo.Order Index"],
            _page.Collection.Rows.Take(3).Select(r => $"{r.ObjectKind} {r.Name} {r.ItemType}"));

        _page.Collection.MoveUpCommand.Execute(_page.Collection.Zones[0].Rows[1]);
        _page.Collection.MoveDownCommand.Execute(_page.Collection.Zones[1].Rows[0]);
        string[] moved = ["由工具執行（2） 1Email,2Id（描述）", "需手動處理（3） 1Amount,2IX_Date,3Id（IDENTITY）"];
        Assert.Equal(moved, Zones());

        _page.Collection.Move(_page.Collection.Zones[0].Rows[0], _page.Collection.Zones[1].Rows[0]);
        Assert.Equal(moved, Zones());

        _page.Collection.SaveCommand.Execute(null);
        Assert.Equal(0, _page.Reload());
        Assert.Equal(moved, Zones());
        Assert.True(_page.Collection.IsSaved);
    }

    [Fact]
    public void Collection_is_not_split_without_manual_items_or_for_a_yaml_target()
    {
        _page.Collect("Email");
        Assert.False(Assert.Single(_page.Collection.Zones).HasTitle);

        var yaml = new ManualPage(targetIsYaml: true).Collect("IX_Date", "Email", "Amount");
        var zone = Assert.Single(yaml.Collection.Zones);
        Assert.Equal(["IX_Date", "Email", "Amount"], zone.Rows.Select(r => r.ItemName));
        Assert.Equal(0, yaml.Diff.ManualCount);
    }

    [Fact]
    public async Task Preview_keeps_manual_items_in_their_own_list()
    {
        _page.Collect(All);
        await _page.Actions.OpenPreviewCommand.ExecuteAsync(null);
        var preview = _page.Dialogs.Preview!;

        Assert.Equal("依清單順序產生 5 段 SQL（正式），其中 3 段需手動處理。", preview.Description);
        Assert.True(preview.ShowManualNotice);
        Assert.DoesNotContain("需手動處理", preview.Text);

        preview.IsAll = false;
        Assert.Equal(
            ["001_Table_dbo.Order_Index_IX_Date.sql", "002_Table_dbo.OrderDetail_Column_Amount.sql", "003_Table_dbo.Customer_Column_Id_IDENTITY.sql"],
            preview.ManualFiles.Select(f => f.Name));
        Assert.Same(preview.Files[0], preview.SelectedFile);
        preview.SelectedManual = preview.ManualFiles[1];
        Assert.Null(preview.SelectedAuto);
        Assert.StartsWith("-- 需手動處理：運算式不同", preview.Text);
        preview.SelectedAuto = preview.Files[1];
        Assert.Null(preview.SelectedManual);
        Assert.False(preview.ShowManualNotice);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Manual_files_are_written_to_their_own_folder(bool single)
    {
        _page.Collect(All);
        var today = $"update_{DateTime.Today:yyyyMMdd}";
        _page.Dialogs.SqlFile = dialog =>
        {
            dialog.IsSingle = single;
            Assert.Equal("需手動處理的 3 個項目會各自存成檔案，不會合併，請自行執行。", dialog.ManualNotice);
            return dialog.CanGenerate;
        };

        await _page.Actions.GenerateSqlFileCommand.ExecuteAsync(null);

        var names = _page.Files.Files.Keys.Select(p => p.Replace('\\', '/')).ToList();
        Assert.Equal(single ? 1 : 2, names.Count(n => !n.Contains("_manual/")));
        Assert.Equal(3, names.Count(n => n.StartsWith($"/sql/{today}_manual/00")));
        Assert.Equal($"完成 {names.Count}", Assert.Single(_page.Actions.Result.Summary).Text);
    }

    [Fact]
    public async Task Execution_skips_manual_items_and_lists_them_with_their_sql()
    {
        _page.Collect("IX_Date", "Email");

        await _page.Actions.ExecuteCommand.ExecuteAsync(null);

        var result = _page.Actions.Result;
        Assert.Equal([("全部成功 1", "ok"), ("需手動處理 1", "warn")], result.Summary.Select(s => (s.Text, s.Tone)));
        Assert.Equal(
            [("✓ 成功", "Table dbo.Customer / 欄位 Email"), ("– 需手動處理", "Table dbo.Order / Index IX_Date")],
            result.ResultRows.Select(r => (r.Status, r.Item!)));
        await result.CopySqlCommand.ExecuteAsync(result.ResultRows[1]);
        Assert.Contains("CREATE INDEX [IX_Date] ON [Order] ([OrderDate] DESC);", _page.Dialogs.Copied);
        await _page.Actions.CopyManualCommand.ExecuteAsync(_page.Collection.Zones[1].Rows[0]);
        Assert.Equal(result.ResultRows[1].Sql, _page.Dialogs.Copied);
    }

    [Fact]
    public async Task List_with_only_manual_items_cannot_be_executed()
    {
        _page.Collect("IX_Date");

        Assert.True(_page.Actions.CanAct);
        Assert.False(_page.Actions.CanExecute);
        await _page.Actions.ExecuteCommand.ExecuteAsync(null);
        Assert.Null(_page.Run);

        await _page.Actions.OpenPreviewCommand.ExecuteAsync(null);
        Assert.Equal("（沒有由工具執行的項目）", _page.Dialogs.Preview!.Text);
        Assert.StartsWith("001_", _page.Dialogs.Preview.SelectedFile!.Name);
    }
}
