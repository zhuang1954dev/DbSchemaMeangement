using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Desktop.ViewModels;
using DbSchemaManager.Domain;

namespace DbSchemaManager.Desktop.Tests;

/// <summary>畫面上的密碼欄。</summary>
public interface IPasswordInput
{
    string Text { get; set; }
    bool ShowBox { get; }
    bool Remembered { get; }
    string Label { get; }
    string RememberedText { get; }
    void Reenter();
}

internal sealed class PasswordInput(PasswordFieldViewModel password) : IPasswordInput
{
    public string Text { get => password.Text; set => password.Text = value; }
    public bool ShowBox => password.ShowBox;
    public bool Remembered => password.IsRemembered;
    public string Label => password.Label;
    public string RememberedText => password.RememberedText;
    public void Reenter() => password.ReenterCommand.Execute(null);
}

/// <summary>選擇比對來源、建立基準版 YAML、執行更新共同的密碼行為。</summary>
public abstract class PasswordTests
{
    protected static readonly ConnectionSettings Erp = new() { Name = "ERP", Kind = DatabaseKind.SqlServer, Host = "h", Database = "erp" };
    protected static readonly ConnectionSettings Crm = new() { Name = "CRM", Kind = DatabaseKind.SqlServer, Host = "h", Database = "crm" };

    protected static readonly ProjectSettings Project = new() { Name = "P", YamlFolder = "/p/yaml", Connections = [Erp, Crm] };

    protected PasswordCache Passwords { get; } = new();

    /// <summary>開啟畫面，預設選取 <see cref="Erp"/>。</summary>
    protected abstract IPasswordInput Open();

    /// <summary>以密碼欄目前的內容連線，回傳使用者接下來看到的密碼欄。</summary>
    protected abstract Task<IPasswordInput> ConnectAsync();

    [Fact]
    public void First_use_shows_an_empty_box()
    {
        var input = Open();

        Assert.True(input.ShowBox);
        Assert.False(input.Remembered);
        Assert.Equal("", input.Text);
        Assert.Equal("ERP 的密碼", input.Label);
    }

    [Fact]
    public void Remembered_password_replaces_the_box_and_is_not_shown()
    {
        Passwords.Set(Erp.Id, "pw");

        var input = Open();

        Assert.False(input.ShowBox);
        Assert.True(input.Remembered);
        Assert.Equal("", input.Text);
        Assert.Equal("✓ 已輸入 ERP 的密碼（工具開著期間記住）", input.RememberedText);
    }

    [Fact]
    public void Last_failed_password_is_filled_in()
    {
        Passwords.Fail(Erp.Id, "bad");

        var input = Open();

        Assert.True(input.ShowBox);
        Assert.False(input.Remembered);
        Assert.Equal("bad", input.Text);
    }

    [Fact]
    public void Reenter_forgets_the_password_and_shows_an_empty_box()
    {
        Passwords.Set(Erp.Id, "pw");
        var input = Open();

        input.Reenter();

        Assert.True(input.ShowBox);
        Assert.False(input.Remembered);
        Assert.Equal("", input.Text);
        Assert.False(Passwords.TryGet(Erp.Id, out _));
        Assert.Equal("", Passwords.LastFailed(Erp.Id));
    }

    [Fact]
    public async Task Successful_connection_remembers_the_password()
    {
        Passwords.Fail(Erp.Id, "bad");
        Open().Text = FakeServer.Password;

        var input = await ConnectAsync();

        Assert.True(input.Remembered);
        Assert.False(input.ShowBox);
        Assert.Equal("", input.Text);
        Assert.True(Passwords.TryGet(Erp.Id, out var saved));
        Assert.Equal(FakeServer.Password, saved);
        Assert.Equal("", Passwords.LastFailed(Erp.Id));
    }

    [Fact]
    public async Task Failed_connection_keeps_the_typed_password_in_the_box()
    {
        Open().Text = "bad";

        AssertFailed(await ConnectAsync());
    }

    [Fact]
    public async Task Failure_with_a_remembered_password_puts_it_back_in_the_box()
    {
        Passwords.Set(Erp.Id, "bad");
        Open();

        AssertFailed(await ConnectAsync());
    }

    private void AssertFailed(IPasswordInput input)
    {
        Assert.True(input.ShowBox);
        Assert.False(input.Remembered);
        Assert.Equal("bad", input.Text);
        Assert.False(Passwords.TryGet(Erp.Id, out _));
        Assert.Equal("bad", Passwords.LastFailed(Erp.Id));
    }
}

/// <summary>可以換連線的畫面：選擇比對來源、建立基準版 YAML。</summary>
public abstract class SwitchablePasswordTests : PasswordTests
{
    protected abstract void Select(ConnectionSettings connection);

    [Fact]
    public void Changing_the_connection_drops_the_typed_password()
    {
        Passwords.Set(Crm.Id, "pw");
        var input = Open();
        input.Text = "typed";

        Select(Crm);
        Assert.True(input.Remembered);
        Assert.False(input.ShowBox);
        Assert.Equal("✓ 已輸入 CRM 的密碼（工具開著期間記住）", input.RememberedText);

        Select(Erp);
        Assert.True(input.ShowBox);
        Assert.Equal("", input.Text);
        Assert.Equal("ERP 的密碼", input.Label);
    }

    [Fact]
    public void Changing_to_a_failed_connection_fills_in_its_password()
    {
        Passwords.Fail(Crm.Id, "bad");
        var input = Open();
        input.Text = "typed";

        Select(Crm);

        Assert.Equal("bad", input.Text);
    }
}
