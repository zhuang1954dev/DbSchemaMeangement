using DbSchemaManager.Application.Settings;

namespace DbSchemaManager.Desktop.ViewModels;

public sealed record OracleConnectByOption(OracleConnectBy Value, string Label)
{
    public static IReadOnlyList<OracleConnectByOption> All { get; } =
    [
        new(OracleConnectBy.ServiceName, "Service Name"),
        new(OracleConnectBy.Sid, "SID"),
    ];
}
