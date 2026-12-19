using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Schemas;

/// <summary>從實際資料庫讀取 schema；每種資料庫一個實作。</summary>
public interface ISchemaReader
{
    DatabaseKind Kind { get; }

    /// <summary>連線或查詢失敗時拋出例外。</summary>
    Task<DatabaseSchema> ReadAsync(ConnectionSettings connection, string password, CancellationToken cancellationToken);
}
