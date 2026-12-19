namespace DbSchemaManager.Application.Connections;

/// <summary>只存在記憶體中，關閉工具後即清除。</summary>
public sealed class PasswordCache
{
    private readonly Dictionary<Guid, string> _passwords = [];

    public bool TryGet(Guid connectionId, out string password) =>
        _passwords.TryGetValue(connectionId, out password!);

    public void Set(Guid connectionId, string password) => _passwords[connectionId] = password;

    public void Remove(Guid connectionId) => _passwords.Remove(connectionId);
}
