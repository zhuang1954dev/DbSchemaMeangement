using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;
using Microsoft.Data.SqlClient;

namespace DbSchemaManager.Infrastructure.SqlServer;

public sealed class SqlServerConnectionTester : IConnectionTester
{
    public DatabaseKind Kind => DatabaseKind.SqlServer;

    public async Task TestAsync(ConnectionSettings connection, string password, CancellationToken cancellationToken)
    {
        await using var sql = new SqlConnection(BuildConnectionString(connection, password));
        await sql.OpenAsync(cancellationToken);
    }

    public static string BuildConnectionString(ConnectionSettings connection, string password) =>
        new SqlConnectionStringBuilder
        {
            DataSource = connection.Port is { } port ? $"{connection.Host},{port}" : connection.Host,
            InitialCatalog = connection.Database,
            UserID = connection.Username,
            Password = password,
            TrustServerCertificate = connection.TrustServerCertificate,
            ConnectTimeout = 15,
        }.ConnectionString;
}
