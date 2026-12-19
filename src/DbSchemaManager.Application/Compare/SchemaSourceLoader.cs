using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Git;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Compare;

/// <summary>把比對來源讀成 schema；資料庫與加密匯出檔的密碼在讀取成功後記在記憶體中。</summary>
public sealed class SchemaSourceLoader(
    IEnumerable<ISchemaReader> readers,
    ISchemaFolderStore folders,
    GitSchemaReader git,
    ISchemaExportStore exports,
    PasswordCache passwords)
{
    private readonly Dictionary<DatabaseKind, ISchemaReader> _readers = readers.ToDictionary(r => r.Kind);
    private readonly Dictionary<string, string> _exportPasswords = [];

    public bool CanRead(DatabaseKind kind) => _readers.ContainsKey(kind);

    /// <summary>資料庫尚未輸入過密碼，或加密的匯出檔尚未輸入過密碼。</summary>
    public bool NeedsPassword(SchemaSource source) => source switch
    {
        DatabaseSource d => !passwords.TryGet(d.Connection.Id, out _),
        ExportFileSource e => exports.IsEncrypted(e.Path) && !_exportPasswords.ContainsKey(e.Path),
        _ => false,
    };

    /// <summary>已輸入過密碼；供畫面顯示「已輸入」。</summary>
    public bool HasPassword(SchemaSource source) => source switch
    {
        DatabaseSource d => passwords.TryGet(d.Connection.Id, out _),
        ExportFileSource e => _exportPasswords.ContainsKey(e.Path),
        _ => false,
    };

    /// <summary>清除已記住的密碼，下次讀取時要重新輸入。</summary>
    public void ForgetPassword(SchemaSource source)
    {
        switch (source)
        {
            case DatabaseSource d:
                passwords.Remove(d.Connection.Id);
                break;
            case ExportFileSource e:
                _exportPasswords.Remove(e.Path);
                break;
        }
    }

    /// <param name="password">null 時使用已記住的密碼。</param>
    /// <returns>YAML 資料夾或 git 版本沒有 schema（沒有 database.yaml）時為 null。</returns>
    /// <exception cref="NotSupportedException">尚未支援讀取這種資料庫。</exception>
    /// <exception cref="PasswordRequiredException"/>
    /// <exception cref="WrongPasswordException"/>
    public async Task<DatabaseSchema?> LoadAsync(
        SchemaSource source, string? password, CancellationToken cancellationToken = default)
    {
        switch (source)
        {
            case DatabaseSource d:
                return await LoadDatabaseAsync(d, password, cancellationToken);
            case FolderSource f:
                return await Task.Run(() => folders.Read(f.Path), cancellationToken);
            case GitVersionSource g:
                return await Task.Run(() => git.Read(g.Folder, g.CommitHash), cancellationToken);
            case ExportFileSource e:
                return await Task.Run(() => LoadExport(e, password), cancellationToken);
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

        if (password is null && !passwords.TryGet(connection.Id, out password))
        {
            throw new PasswordRequiredException();
        }

        try
        {
            var schema = await reader.ReadAsync(connection, password, cancellationToken);
            passwords.Set(connection.Id, password);
            return schema;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            passwords.Remove(connection.Id);
            throw;
        }
    }

    private DatabaseSchema LoadExport(ExportFileSource source, string? password)
    {
        if (!exports.IsEncrypted(source.Path))
        {
            return exports.Read(source.Path, null);
        }

        if (password is null && !_exportPasswords.TryGetValue(source.Path, out password))
        {
            throw new PasswordRequiredException();
        }

        try
        {
            var schema = exports.Read(source.Path, password);
            _exportPasswords[source.Path] = password;
            return schema;
        }
        catch (WrongPasswordException)
        {
            _exportPasswords.Remove(source.Path);
            throw;
        }
    }
}
