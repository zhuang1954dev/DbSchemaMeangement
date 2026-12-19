using DbSchemaManager.Domain;

namespace DbSchemaManager.Application.Settings;

public sealed record ConnectionSettings
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; init; } = "";
    public DatabaseKind Kind { get; init; }
    public string Host { get; init; } = "";
    public int? Port { get; init; }
    public string Database { get; init; } = "";
    public string Username { get; init; } = "";

    /// <summary>只用於 SQL Server：為 true 時不驗證伺服器憑證。</summary>
    public bool TrustServerCertificate { get; init; }

    /// <summary>只用於 Oracle：Database 欄位填的是 Service Name 或 SID。</summary>
    public OracleConnectBy OracleConnectBy { get; init; }
}
