using DbSchemaManager.Application.Settings;
using DbSchemaManager.Infrastructure.Oracle;
using DbSchemaManager.Infrastructure.SqlServer;

namespace DbSchemaManager.Infrastructure.Tests;

public class ConnectionStringTests
{
    private static readonly ConnectionSettings Connection =
        new() { Host = "db.local", Database = "ERP", Username = "app" };

    [Fact]
    public void SqlServer_uses_host_comma_port_when_port_given()
    {
        var cs = SqlServerConnectionTester.BuildConnectionString(Connection with { Port = 1500 }, "pw");

        Assert.Contains("Data Source=db.local,1500", cs);
        Assert.Contains("Initial Catalog=ERP", cs);
    }

    [Fact]
    public void SqlServer_uses_host_only_without_port()
    {
        var cs = SqlServerConnectionTester.BuildConnectionString(Connection, "pw");

        Assert.Contains("Data Source=db.local;", cs);
    }

    [Fact]
    public void SqlServer_validates_certificate_by_default()
    {
        var cs = SqlServerConnectionTester.BuildConnectionString(Connection, "pw");

        Assert.Contains("Trust Server Certificate=False", cs);
    }

    [Fact]
    public void SqlServer_trusts_certificate_when_enabled()
    {
        var cs = SqlServerConnectionTester.BuildConnectionString(Connection with { TrustServerCertificate = true }, "pw");

        Assert.Contains("Trust Server Certificate=True", cs);
    }

    [Fact]
    public void Oracle_uses_ezconnect_with_default_port()
    {
        var cs = OracleConnectionTester.BuildConnectionString(Connection, "pw");

        Assert.Contains("DATA SOURCE=db.local:1521/ERP", cs, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Oracle_sid_uses_connect_descriptor()
    {
        var cs = OracleConnectionTester.BuildConnectionString(
            Connection with { Port = 1522, OracleConnectBy = OracleConnectBy.Sid }, "pw");

        Assert.Contains(
            "(DESCRIPTION=(ADDRESS=(PROTOCOL=TCP)(HOST=db.local)(PORT=1522))(CONNECT_DATA=(SID=ERP)))",
            cs, StringComparison.OrdinalIgnoreCase);
    }
}
