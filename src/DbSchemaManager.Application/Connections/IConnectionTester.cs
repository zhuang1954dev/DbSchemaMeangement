using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;

namespace DbSchemaManager.Application.Connections;

public interface IConnectionTester
{
    DatabaseKind Kind { get; }

    /// <summary>連線失敗時拋出例外。</summary>
    Task TestAsync(ConnectionSettings connection, string password, CancellationToken cancellationToken);
}
