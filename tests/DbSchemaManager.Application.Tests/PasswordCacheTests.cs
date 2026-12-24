using DbSchemaManager.Application.Connections;

namespace DbSchemaManager.Application.Tests;

public class PasswordCacheTests
{
    private readonly PasswordCache _passwords = new();
    private readonly Guid _id = Guid.NewGuid();

    [Fact]
    public async Task Success_remembers_the_password()
    {
        _passwords.Fail(_id, "bad");

        Assert.Equal("used pw", await _passwords.UseAsync(_id, "pw", p => Task.FromResult($"used {p}")));

        Assert.True(_passwords.TryGet(_id, out var saved));
        Assert.Equal("pw", saved);
        Assert.Equal("", _passwords.LastFailed(_id));
    }

    [Fact]
    public async Task Failure_forgets_the_password_and_keeps_it_as_last_failed()
    {
        _passwords.Set(_id, "bad");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _passwords.UseAsync<bool>(_id, "bad", _ => throw new InvalidOperationException()));

        Assert.False(_passwords.TryGet(_id, out _));
        Assert.Equal("bad", _passwords.LastFailed(_id));
    }

    [Fact]
    public async Task Cancellation_changes_nothing()
    {
        _passwords.Set(_id, "pw");

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => _passwords.UseAsync<bool>(_id, "other", _ => throw new OperationCanceledException()));

        Assert.True(_passwords.TryGet(_id, out var saved));
        Assert.Equal("pw", saved);
    }
}
