using DbSchemaManager.Application.Collections;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Desktop.ViewModels;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Desktop.Tests;

/// <summary>比對第一步：基準選資料庫連線，目標為專案 YAML。</summary>
public class ComparePasswordTests : PasswordTests
{
    private CompareViewModel _page = null!;

    private SourceEditorViewModel Side => _page.BaseSide;

    protected override IPasswordInput Open()
    {
        var folders = new FakeFolders();
        folders.Schemas[Project.YamlFolder] = new DatabaseSchema(DatabaseKind.SqlServer, [new Table("dbo.T", [])]);
        var loader = new SchemaSourceLoader([new FakeServer()], folders, Passwords);
        _page = new CompareViewModel(Project,
            new CompareDependencies(new CompareService(loader), loader, new FakeCollections(),
                new CollectionSqlService([new FakeGenerator()], [], [], new FakeFileWriter()), Passwords,
                new YamlApplyService(folders, new FakeGit())),
            new FakeDialogs(), () => { });
        _page.TargetSide.SelectedCategory = _page.TargetSide.Categories.Single(c => !c.IsDatabase);
        return new Input(Side);
    }

    protected override void Select(ConnectionSettings connection) =>
        Side.SelectedChoice = Side.Choices.Single(c => c.Connection == connection);

    protected override async Task<IPasswordInput> ConnectAsync()
    {
        await _page.StartCommand.ExecuteAsync(null);
        return new Input(Side);
    }

    private void SelectTemp() => Side.SelectedChoice = Side.Choices.Single(c => c.Type == SourceType.TempConnection);

    [Fact]
    public async Task Failure_stays_on_the_first_step_with_the_message()
    {
        Open().Text = "bad";

        await ConnectAsync();

        Assert.Equal(1, _page.Step);
        Assert.Equal(FakeServer.LoginFailed, _page.Error);
    }

    [Fact]
    public async Task Empty_password_is_refused()
    {
        Open();

        await ConnectAsync();

        Assert.Equal("請輸入 連線 ERP 的密碼", _page.Error);
    }

    [Fact]
    public void Yaml_folder_has_no_password()
    {
        Passwords.Set(Erp.Id, "pw");
        var input = Open();

        Side.SelectedCategory = Side.Categories.Single(c => !c.IsDatabase);

        Assert.False(input.ShowBox);
        Assert.False(input.Remembered);
    }

    [Fact]
    public async Task Manual_connection_is_labelled_and_remembered()
    {
        var input = Open();
        SelectTemp();
        Assert.True(input.ShowBox);
        Assert.Equal("臨時連線 的密碼", input.Label);

        // 先輸入密碼、後填連線欄位時，密碼不會被清除
        input.Text = FakeServer.Password;
        Side.RefreshPassword();
        Assert.Equal(FakeServer.Password, input.Text);

        Side.TempHost = "h";
        Side.TempDatabase = "d";
        await ConnectAsync();
        Assert.True(input.Remembered);
        Assert.Equal("✓ 已輸入 臨時連線 的密碼（工具開著期間記住）", input.RememberedText);

        // 連線欄位不完整時不知道是哪個連線，不清除記住的密碼
        Side.TempHost = "";
        input.Reenter();
        Assert.True(input.ShowBox);
        Side.TempHost = "h";
        Side.RefreshPassword();
        Assert.True(input.Remembered);
    }

    private sealed class Input(SourceEditorViewModel side) : IPasswordInput
    {
        public string Text { get => side.Password; set => side.Password = value; }
        public bool ShowBox => side.ShowPasswordBox;
        public bool Remembered => side.PasswordRemembered;
        public string Label => side.PasswordLabel;
        public string RememberedText => side.PasswordRememberedText;
        public void Reenter() => side.ReenterPasswordCommand.Execute(null);
    }
}
