using DbSchemaManager.Domain.Compare;

namespace DbSchemaManager.Domain.Schema;

/// <summary>一個物件，或 table 底下的一個欄位、constraint（<see cref="ChildKind"/> 不為 null）。</summary>
public sealed record ObjectRef(
    SchemaObjectKind Kind, string Name, SchemaChildKind? ChildKind = null, string? ChildName = null)
{
    /// <summary>例如 <c>dbo.P1</c>、<c>dbo.T.CK_T</c>。</summary>
    public string DisplayName => ChildName is null ? Name : $"{Name}.{ChildName}";
}

/// <param name="Blocks">
/// <paramref name="User"/> 存在時不能刪除 <paramref name="Used"/>；false 表示只影響重建的順序，例如 view 使用一般的 function。
/// </param>
public sealed record ObjectUse(ObjectRef Used, ObjectRef User, bool Blocks = true);

public enum PermissionState
{
    Grant,
    GrantWithGrantOption,
    Deny,
}

/// <param name="Column">只授權單一欄位時的欄位名稱。</param>
public sealed record ObjectPermission(
    ObjectRef Object, string Permission, string Grantee, PermissionState State, string? Column = null);

/// <summary>建立 SQL Server 程式物件時的 <c>SET</c> 設定；只列出不是兩項都 ON 的物件。</summary>
public sealed record ModuleSettings(ObjectRef Object, bool AnsiNulls, bool QuotedIdentifier);

/// <summary>
/// 刪除重建 Type 時需要的資訊：哪些物件使用 Type、授權，以及工具不能重建的物件。只在比對時從目標資料庫讀取，不存進 YAML。
/// </summary>
public sealed record TypeDependencies(
    IReadOnlyList<ObjectUse> Uses,
    IReadOnlyList<ObjectPermission>? Permissions = null,
    IReadOnlyList<ObjectRef>? NotRebuildable = null,
    IReadOnlyList<ModuleSettings>? Settings = null)
{
    public IReadOnlyList<ObjectPermission> Permissions { get; init; } = Permissions ?? [];
    public IReadOnlyList<ObjectRef> NotRebuildable { get; init; } = NotRebuildable ?? [];
    public IReadOnlyList<ModuleSettings> Settings { get; init; } = Settings ?? [];

    /// <summary>
    /// 刪除 <paramref name="types"/> 前要先刪除的物件加上 <paramref name="types"/> 本身，依刪除的順序排列：
    /// 使用者在前、被使用的在後。重建時順序相反。
    /// </summary>
    public IReadOnlyList<ObjectRef> DropOrder(IEnumerable<ObjectRef> types)
    {
        var roots = types.ToList();
        var affected = new HashSet<ObjectRef>(roots);
        var pending = new Queue<ObjectRef>(roots);
        var blocking = Uses.Where(u => u.Blocks).ToLookup(u => u.Used, u => u.User);
        while (pending.TryDequeue(out var used))
        {
            foreach (var user in blocking[used].Where(affected.Add))
            {
                pending.Enqueue(user);
            }
        }

        var users = Uses.Where(u => affected.Contains(u.User)).ToLookup(u => u.Used, u => u.User);
        var visited = new HashSet<ObjectRef>();
        var result = new List<ObjectRef>();
        foreach (var root in roots)
        {
            Visit(root);
        }

        return result;

        void Visit(ObjectRef item)
        {
            if (!visited.Add(item))
            {
                return;
            }

            foreach (var user in users[item].OrderBy(u => u.Kind).ThenBy(u => u.DisplayName, StringComparer.Ordinal))
            {
                Visit(user);
            }

            result.Add(item);
        }
    }

    /// <summary>
    /// 直接或間接使用 <paramref name="type"/>、工具不能刪除重建的物件：table 的欄位與 <see cref="NotRebuildable"/>。
    /// </summary>
    public IReadOnlyList<ObjectRef> BlockersOf(ObjectRef type) =>
        DropOrder([type]).Where(o => o != type && !CanRebuild(o)).ToList();

    public bool CanRebuild(ObjectRef item) => item.ChildKind != SchemaChildKind.Column && !NotRebuildable.Contains(item);
}
