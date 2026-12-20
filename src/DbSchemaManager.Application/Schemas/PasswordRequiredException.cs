namespace DbSchemaManager.Application.Schemas;

/// <summary>資料庫連線沒有提供密碼。</summary>
public sealed class PasswordRequiredException() : Exception("需要輸入密碼");
