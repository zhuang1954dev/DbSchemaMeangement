namespace DbSchemaManager.Application.Connections;

/// <summary>只存在記憶體中，關閉工具後即清除。</summary>
public sealed class PasswordCache
{
    private readonly Dictionary<Guid, string> _passwords = [];
    private readonly Dictionary<Guid, string> _failed = [];

    public bool TryGet(Guid connectionId, out string password) =>
        _passwords.TryGetValue(connectionId, out password!);

    /// <summary>上次連線失敗時使用的密碼，供密碼欄帶入；沒有時為空字串。</summary>
    public string LastFailed(Guid connectionId) => _failed.GetValueOrDefault(connectionId, "");

    public void Set(Guid connectionId, string password)
    {
        _passwords[connectionId] = password;
        _failed.Remove(connectionId);
    }

    /// <summary>連線失敗：不再視為已記住，但保留給密碼欄帶入。</summary>
    public void Fail(Guid connectionId, string password)
    {
        _passwords.Remove(connectionId);
        _failed[connectionId] = password;
    }

    public void Remove(Guid connectionId)
    {
        _passwords.Remove(connectionId);
        _failed.Remove(connectionId);
    }
}
