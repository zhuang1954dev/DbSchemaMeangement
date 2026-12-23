using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;

namespace DbSchemaManager.Application.Tests;

public class ConnectionTestServiceTests
{
    private sealed class FakeTester(string correctPassword) : IConnectionTester
    {
        public DatabaseKind Kind => DatabaseKind.SqlServer;
        public List<string> ReceivedPasswords { get; } = [];

        public Task TestAsync(ConnectionSettings connection, string password, CancellationToken cancellationToken)
        {
            ReceivedPasswords.Add(password);
            return password == correctPassword ? Task.CompletedTask : throw new InvalidOperationException("登入失敗");
        }
    }

    private static readonly ConnectionSettings Connection = new() { Name = "Prod", Kind = DatabaseKind.SqlServer };

    [Fact]
    public async Task Successful_test_remembers_password()
    {
        var tester = new FakeTester("pw");
        var service = new ConnectionTestService([tester], new PasswordCache());

        Assert.True(service.NeedsPassword(Connection.Id));
        var first = await service.TestAsync(Connection, "pw");
        var second = await service.TestAsync(Connection, null);

        Assert.True(first.Success);
        Assert.True(second.Success);
        Assert.False(service.NeedsPassword(Connection.Id));
        Assert.Equal(["pw", "pw"], tester.ReceivedPasswords);
    }

    [Fact]
    public async Task Failed_test_does_not_remember_password()
    {
        var service = new ConnectionTestService([new FakeTester("pw")], new PasswordCache());

        var result = await service.TestAsync(Connection, "wrong");

        Assert.False(result.Success);
        Assert.Equal("登入失敗", result.Message);
        Assert.True(service.NeedsPassword(Connection.Id));
        Assert.Equal("wrong", service.LastFailedPassword(Connection.Id));

        await service.TestAsync(Connection, "pw");

        Assert.Equal("", service.LastFailedPassword(Connection.Id));
    }

    [Fact]
    public async Task New_cache_requires_password_again()
    {
        var first = new ConnectionTestService([new FakeTester("pw")], new PasswordCache());
        await first.TestAsync(Connection, "pw");

        var restarted = new ConnectionTestService([new FakeTester("pw")], new PasswordCache());

        Assert.True(restarted.NeedsPassword(Connection.Id));
    }

    [Fact]
    public async Task Unsupported_kind_returns_failure()
    {
        var service = new ConnectionTestService([new FakeTester("pw")], new PasswordCache());

        var result = await service.TestAsync(Connection with { Kind = DatabaseKind.MySql }, "pw");

        Assert.False(service.IsSupported(DatabaseKind.MySql));
        Assert.False(result.Success);
    }

    [Fact]
    public async Task Forget_removes_remembered_password()
    {
        var service = new ConnectionTestService([new FakeTester("pw")], new PasswordCache());
        await service.TestAsync(Connection, "pw");

        await service.TestAsync(Connection, "wrong");
        service.Forget(Connection.Id);

        Assert.True(service.NeedsPassword(Connection.Id));
        Assert.Equal("", service.LastFailedPassword(Connection.Id));
    }
}
