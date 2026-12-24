using DbSchemaManager.Application.Collections;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Desktop.ViewModels;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Desktop.Tests;

/// <summary>執行更新：視窗關閉後才連線，所以連線後的密碼欄是再次開啟的視窗。</summary>
public class ExecutePasswordTests : PasswordTests
{
    private static readonly IReadOnlyList<ExecuteTarget> Targets =
        [new("ERP", "ERP", Erp), new("CRM", "CRM", Crm)];

    private static readonly CompareResult Compare = new(
        [new SchemaDifference(SchemaObjectKind.Table, "dbo.T", null, null, DifferenceKind.Added)],
        false, DatabaseKind.SqlServer, DatabaseKind.SqlServer,
        new DatabaseSchema(DatabaseKind.SqlServer, [new Table("dbo.T", [])]), new DatabaseSchema(DatabaseKind.SqlServer));

    private readonly CollectionSqlService _sql = new([new FakeGenerator()], [new FakeServer()], [], new FakeFileWriter());
    private ExecuteDialogViewModel _dialog = null!;

    protected override IPasswordInput Open() => Open(Targets);

    private IPasswordInput Open(IReadOnlyList<ExecuteTarget> targets)
    {
        _dialog = new ExecuteDialogViewModel(
            targets, null, _sql, _sql.Generate(DatabaseKind.SqlServer, Compare.Differences, Compare), Passwords);
        return new Input(_dialog);
    }

    protected override void Select(ConnectionSettings connection) =>
        _dialog.SelectedTarget = Targets.Single(t => t.Connection == connection);

    protected override async Task<IPasswordInput> ConnectAsync()
    {
        await ExecuteAsync();
        return Open();
    }

    private async Task<CollectionActionsViewModel> ExecuteAsync()
    {
        var typed = _dialog.EffectivePassword;
        var dialogs = new FakeDialogs
        {
            Execute = dialog =>
            {
                if (new Input(dialog) is { ShowBox: true } input)
                {
                    input.Text = typed;
                }

                dialog.ConfirmText = "ERP";
                Assert.True(dialog.CanExecute);
                return true;
            },
        };
        var diff = new DiffViewModel(Compare, "基準", "目標");
        diff.Selection.Set(diff.Selection.Items.Single(), true);
        var collection = new CollectionViewModel(
            diff, new FakeCollections(), null, new SavedSource(), new SavedSource(), new(Guid.NewGuid(), "", null, null), true);
        var folder = new YamlFolderOption("yaml", "/yaml");
        var actions = new CollectionActionsViewModel(collection, diff, new CollectionActionsContext(
            Compare, _sql, Passwords, dialogs, Targets, null, "/sql",
            new YamlApplyService(new FakeFolders(), new FakeGit()), [folder], folder, null, "基準", "目標"));
        await actions.ExecuteCommand.ExecuteAsync(null);
        Assert.True(actions.HasResult);
        return actions;
    }

    [Fact]
    public async Task Failure_shows_the_message_in_the_result_panel()
    {
        Open().Text = "bad";

        var actions = await ExecuteAsync();

        Assert.Equal("無法執行", Assert.Single(actions.Summary).Text);
        Assert.Equal(FakeServer.LoginFailed, actions.ResultError);
    }

    [Fact]
    public void Execute_is_enabled_when_the_password_is_typed()
    {
        var input = Open();
        _dialog.ConfirmText = "ERP";
        Assert.False(_dialog.CanExecute);
        var changed = new List<string?>();
        _dialog.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        input.Text = "pw";

        Assert.True(_dialog.CanExecute);
        Assert.Contains(nameof(_dialog.CanExecute), changed);
    }

    [Fact]
    public void Execute_is_disabled_again_after_reenter()
    {
        Passwords.Set(Erp.Id, "pw");
        var input = Open();
        _dialog.ConfirmText = "ERP";
        Assert.True(_dialog.CanExecute);
        Assert.Equal("pw", _dialog.EffectivePassword);
        var changed = new List<string?>();
        _dialog.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        input.Reenter();

        Assert.False(_dialog.CanExecute);
        Assert.Contains(nameof(_dialog.CanExecute), changed);
    }

    [Fact]
    public void No_target_has_no_password()
    {
        var input = Open([]);

        Assert.False(input.ShowBox);
        Assert.False(input.Remembered);
    }

    private sealed class Input(ExecuteDialogViewModel dialog) : IPasswordInput
    {
        public string Text { get => dialog.Password; set => dialog.Password = value; }
        public bool ShowBox => dialog.ShowPasswordBox;
        public bool Remembered => dialog.PasswordRemembered;
        public string Label => dialog.PasswordLabel;
        public string RememberedText => dialog.PasswordRememberedText;
        public void Reenter() => dialog.ReenterPasswordCommand.Execute(null);
    }
}
