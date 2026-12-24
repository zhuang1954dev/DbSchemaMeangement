using DbSchemaManager.Application.Browse;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Desktop.ViewModels;

namespace DbSchemaManager.Desktop.Tests;

public class BaselinePasswordTests : PasswordTests
{
    private BaselineYamlDialogViewModel _dialog = null!;

    protected override IPasswordInput Open() => Open(Project);

    private IPasswordInput Open(ProjectSettings project)
    {
        var folders = new FakeFolders();
        var loader = new SchemaSourceLoader([new FakeServer()], folders, Passwords);
        _dialog = new BaselineYamlDialogViewModel(new BaselineYamlService(loader, folders), project, new FakeDialogs());
        return new Input(_dialog);
    }

    protected override void Select(ConnectionSettings connection) =>
        _dialog.SelectedConnection = _dialog.Connections.Single(c => c.Connection == connection);

    protected override async Task<IPasswordInput> ConnectAsync()
    {
        await _dialog.CreateCommand.ExecuteAsync(null);
        return new Input(_dialog);
    }

    [Fact]
    public async Task Failure_keeps_the_dialog_open_with_the_message()
    {
        var created = false;
        Open().Text = "bad";
        _dialog.Created += () => created = true;

        await ConnectAsync();

        Assert.False(created);
        Assert.Equal(FakeServer.LoginFailed, _dialog.Error);
    }

    [Fact]
    public async Task Empty_password_is_refused()
    {
        Open();

        await ConnectAsync();

        Assert.Equal("請輸入 ERP 的密碼", _dialog.Error);
    }

    [Fact]
    public void Project_without_connections_has_no_password()
    {
        var input = Open(new ProjectSettings());

        Assert.False(input.ShowBox);
        Assert.False(input.Remembered);
    }

    private sealed class Input(BaselineYamlDialogViewModel dialog) : IPasswordInput
    {
        public string Text { get => dialog.Password; set => dialog.Password = value; }
        public bool ShowBox => dialog.ShowPasswordBox;
        public bool Remembered => dialog.PasswordRemembered;
        public string Label => dialog.PasswordLabel;
        public string RememberedText => dialog.PasswordRememberedText;
        public void Reenter() => dialog.ReenterPasswordCommand.Execute(null);
    }
}
