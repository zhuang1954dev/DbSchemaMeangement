using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Schemas;

/// <summary>加密的匯出檔沒有提供密碼。</summary>
public sealed class PasswordRequiredException() : Exception("匯出檔已加密，需要輸入密碼");

/// <summary>加密的匯出檔密碼錯誤（或檔案已損毀）；不會產生部分結果。</summary>
public sealed class WrongPasswordException() : Exception("密碼錯誤，或匯出檔已損毀");

/// <summary>schema 與單一 YAML 匯出檔之間的讀寫；內容與 YAML 資料夾相同，可選擇加密整個檔案。</summary>
public interface ISchemaExportStore
{
    /// <param name="password">null 或空字串時不加密。</param>
    void Write(string path, DatabaseSchema schema, string? password);

    bool IsEncrypted(string path);

    /// <exception cref="PasswordRequiredException"/>
    /// <exception cref="WrongPasswordException"/>
    DatabaseSchema Read(string path, string? password);
}
