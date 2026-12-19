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

    /// <remarks>Service Name 用 EZConnect 格式 host:port/service；SID 用完整的 connect descriptor。</remarks>
    public static string BuildConnectionString(ConnectionSettings connection, string password) =>
        new OracleConnectionStringBuilder
        {
            DataSource = BuildDataSource(connection),
            UserID = connection.Username,
            Password = password,
            ConnectionTimeout = 15,
        }.ConnectionString;

    private static string BuildDataSource(ConnectionSettings connection)
    {
        var port = connection.Port ?? DefaultPort;
        return connection.OracleConnectBy == OracleConnectBy.Sid
            ? $"(DESCRIPTION=(ADDRESS=(PROTOCOL=TCP)(HOST={connection.Host})(PORT={port}))(CONNECT_DATA=(SID={connection.Database})))"
            : $"{connection.Host}:{port}/{connection.Database}";
    }
}
