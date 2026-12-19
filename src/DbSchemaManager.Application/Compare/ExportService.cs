using DbSchemaManager.Application.Schemas;

namespace DbSchemaManager.Application.Compare;

/// <summary>把比對來源的完整 schema 匯出成單一 YAML 檔，可選擇加密。</summary>
public sealed class ExportService(SchemaSourceLoader loader, ISchemaExportStore exports)
{
    /// <summary>勾選加密時，密碼不可空白且兩次輸入必須相同；回傳錯誤訊息，沒有問題時為 null。</summary>
    public static string? ValidatePassword(bool encrypt, string password, string confirm) =>
        !encrypt ? null
        : password.Length == 0 ? "請輸入密碼"
        : password != confirm ? "兩次輸入的密碼不一致"
        : null;

    /// <param name="sourcePassword">來源（資料庫或加密的匯出檔）的密碼；null 時使用已記住的密碼。</param>
    /// <param name="exportPassword">null 或空字串時不加密。</param>
    /// <exception cref="InvalidOperationException">來源是沒有 schema 的 YAML 資料夾。</exception>
    public async Task ExportAsync(
        SchemaSource source, string? sourcePassword, string path, string? exportPassword,
        CancellationToken cancellationToken = default)
    {
        var schema = await loader.LoadAsync(source, sourcePassword, cancellationToken)
                     ?? throw new InvalidOperationException("來源沒有 schema 可以匯出");
        await Task.Run(() => exports.Write(path, schema, exportPassword), cancellationToken);
    }
}
