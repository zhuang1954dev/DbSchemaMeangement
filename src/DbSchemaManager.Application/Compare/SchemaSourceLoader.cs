using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Compare;

/// <summary>把比對來源讀成 schema；資料庫的密碼在讀取成功後記在記憶體中。</summary>
public sealed class SchemaSourceLoader(
    IEnumerable<ISchemaReader> readers,
    ISchemaFolderStore folders,
    PasswordCache passwords)
{
    private readonly Dictionary<DatabaseKind, ISchemaReader> _readers = readers.ToDictionary(r => r.Kind);

    public PasswordCache Passwords { get; } = passwords;

    public bool CanRead(DatabaseKind kind) => _readers.ContainsKey(kind);

    /// <summary>資料庫尚未輸入過密碼。</summary>
    public bool NeedsPassword(SchemaSource source) => source switch
    {
        DatabaseSource d => !Passwords.TryGet(d.Connection.Id, out _),
        _ => false,
    };

    /// <param name="password">null 時使用已記住的密碼。</param>
    /// <returns>YAML 資料夾沒有 schema（沒有 database.yaml）時為 null。</returns>
    /// <exception cref="NotSupportedException">尚未支援讀取這種資料庫。</exception>
    /// <exception cref="PasswordRequiredException"/>
    public async Task<DatabaseSchema?> LoadAsync(
        SchemaSource source, string? password, CancellationToken cancellationToken = default)
    {
        switch (source)
        {
            case DatabaseSource d:
                return await LoadDatabaseAsync(d, password, cancellationToken);
            case FolderSource f:
                return await Task.Run(() => folders.Read(f.Path), cancellationToken);
            default:
                throw new ArgumentOutOfRangeException(nameof(source));
        }
    }

    private async Task<DatabaseSchema> LoadDatabaseAsync(
        DatabaseSource source, string? password, CancellationToken cancellationToken)
    {
        var connection = source.Connection;
        if (!_readers.TryGetValue(connection.Kind, out var reader))
        {
            throw new NotSupportedException("尚未支援讀取這種資料庫的 schema");
        }

        if (password is null && !Passwords.TryGet(connection.Id, out password))
        {
            throw new PasswordRequiredException();
        }

        return await Passwords.UseAsync(connection.Id, password, p => reader.ReadAsync(connection, p, cancellationToken));
    }
}
