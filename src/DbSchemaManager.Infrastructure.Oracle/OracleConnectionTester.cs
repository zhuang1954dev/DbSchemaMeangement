using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;
using Oracle.ManagedDataAccess.Client;

namespace DbSchemaManager.Infrastructure.Oracle;

public sealed class OracleConnectionTester : IConnectionTester
{
    private const int DefaultPort = 1521;

    public DatabaseKind Kind => DatabaseKind.Oracle;

    public async Task TestAsync(ConnectionSettings connection, string password, CancellationToken cancellationToken)
    {
        await using var oracle = new OracleConnection(BuildConnectionString(connection, password));
        await oracle.OpenAsync(cancellationToken);
    }

    /// <remarks>Database 填 service name，以 EZConnect 格式 host:port/service 連線。</remarks>
    public static string BuildConnectionString(ConnectionSettings connection, string password) =>
        new OracleConnectionStringBuilder
        {
            DataSource = $"{connection.Host}:{connection.Port ?? DefaultPort}/{connection.Database}",
            UserID = connection.Username,
            Password = password,
            ConnectionTimeout = 15,
        }.ConnectionString;
}
