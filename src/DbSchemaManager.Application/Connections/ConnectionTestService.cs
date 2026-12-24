using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;

namespace DbSchemaManager.Application.Connections;

public sealed record ConnectionTestResult(bool Success, string Message);

public sealed class ConnectionTestService(IEnumerable<IConnectionTester> testers, PasswordCache passwords)
{
    private readonly Dictionary<DatabaseKind, IConnectionTester> _testers = testers.ToDictionary(t => t.Kind);

    public bool IsSupported(DatabaseKind kind) => _testers.ContainsKey(kind);

    public bool NeedsPassword(Guid connectionId) => !passwords.TryGet(connectionId, out _);

    /// <param name="password">null 時使用已記住的密碼。</param>
    public async Task<ConnectionTestResult> TestAsync(
        ConnectionSettings connection, string? password, CancellationToken cancellationToken = default)
    {
        if (!_testers.TryGetValue(connection.Kind, out var tester))
        {
            return new ConnectionTestResult(false, "尚未支援這種資料庫的測試連線");
        }

        if (password is null && !passwords.TryGet(connection.Id, out password))
        {
            return new ConnectionTestResult(false, "需要輸入密碼");
        }

        try
        {
            await passwords.UseAsync(connection.Id, password, async p =>
            {
                await tester.TestAsync(connection, p, cancellationToken);
                return true;
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new ConnectionTestResult(false, ex.Message);
        }

        return new ConnectionTestResult(true, "連線成功");
    }

    public string LastFailedPassword(Guid connectionId) => passwords.LastFailed(connectionId);

    public void Forget(Guid connectionId) => passwords.Remove(connectionId);
}
