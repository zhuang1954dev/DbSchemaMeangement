using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Git;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Collections;

public enum FileChangeKind
{
    Added,
    Modified,
    Deleted,
}

/// <summary>套用時異動的一個物件檔；<see cref="Path"/> 相對於 YAML 資料夾，例如 <c>tables/dbo.Customer.yaml</c>。</summary>
public sealed record FileChange(string Path, FileChangeKind Kind);

/// <summary>
/// 套用到 YAML 的計畫：<see cref="Error"/> 不為 null 時不能套用（例如資料夾的資料庫種類與基準不同）。
/// </summary>
public sealed record ApplyPlan(string Folder, DatabaseSchema? Result, IReadOnlyList<FileChange> Files, string? Error = null)
{
    /// <summary>名稱只差大小寫、還沒選擇保留哪一個的物件；這些物件不列在 <see cref="Files"/>。</summary>
    public IReadOnlyList<CaseConflict> Conflicts { get; init; } = [];

    /// <summary>收集清單中的物件；<see cref="Conflicts"/> 中不在這裡的物件是 YAML 資料夾現有的。</summary>
    public IReadOnlySet<SchemaObjectKey> Collected { get; init; } = new HashSet<SchemaObjectKey>();
}

/// <summary>把收集清單套用到 YAML 資料夾，或套用到專案 YAML 後 commit（只 commit 這個資料夾內的檔案）。</summary>
public sealed class YamlApplyService(ISchemaFolderStore folders, IGitService git)
{
    /// <summary>
    /// 讀取資料夾目前的 schema，把收集項目改成基準的內容；資料夾沒有 schema 時視為與基準同種類的空 schema。
    /// 依清單順序列出異動的物件檔，同一個物件只列一次；內容與資料夾目前相同的物件不列出。
    /// </summary>
    /// <param name="kept">名稱只差大小寫的物件中，選擇保留的物件；還沒選擇時為 null。</param>
    public ApplyPlan Plan(string folder, IReadOnlyList<SchemaDifference> items, CompareResult compare,
        IReadOnlyList<SchemaObjectKey>? kept = null)
    {
        var baseSchema = compare.BaseSchema ?? new DatabaseSchema(compare.BaseKind);
        DatabaseSchema? current;
        try
        {
            current = Directory.Exists(folder) ? folders.Read(folder) : null;
        }
        catch (Exception ex)
        {
            // YAML 格式錯誤等讀取失敗
            return new ApplyPlan(folder, null, [], $"無法讀取 YAML 資料夾：{ex.Message}");
        }

        current ??= new DatabaseSchema(baseSchema.Kind);
        if (current.Kind != baseSchema.Kind)
        {
            return new ApplyPlan(folder, null, [],
                $"YAML 資料夾的資料庫種類（{current.Kind}）與基準（{baseSchema.Kind}）不同，不能套用");
        }

        var result = CaseConflicts.Keep(SchemaApplier.Apply(baseSchema, current, items), kept ?? []);
        var conflicts = CaseConflicts.Find(result);
        var undecided = conflicts.SelectMany(c => c.Names.Select(n => new SchemaObjectKey(c.Kind, n))).ToHashSet();
        var collected = items.Select(d => new SchemaObjectKey(d.ObjectKind, d.ObjectName)).ToHashSet();
        var changed = SchemaComparer.Compare(result, current).Select(d => new SchemaObjectKey(d.ObjectKind, d.ObjectName)).Distinct().ToList();
        // 沒有收集、但因為選擇保留另一個物件而移除的物件，列在最後
        var files = collected.Where(changed.Contains).Concat(changed.Where(o => !collected.Contains(o)))
            .Where(o => !undecided.Contains(o))
            .Select(o => new FileChange(
                folders.RelativePath(o.Kind, o.Name),
                Exists(current, o.Kind, o.Name)
                    ? Exists(result, o.Kind, o.Name) ? FileChangeKind.Modified : FileChangeKind.Deleted
                    : FileChangeKind.Added))
            .ToList();
        return new ApplyPlan(folder, result, files) { Conflicts = conflicts, Collected = collected };
    }

    /// <exception cref="InvalidOperationException">計畫有錯誤，不能套用。</exception>
    public void Apply(ApplyPlan plan)
    {
        if (plan.Result is null)
        {
            throw new InvalidOperationException(plan.Error);
        }

        folders.Write(plan.Folder, plan.Result);
    }

    /// <summary>名稱只差大小寫的物件在異動清單中的檔案路徑，順序同 <see cref="CaseConflict.Names"/>。</summary>
    public IReadOnlyList<string> Paths(CaseConflict conflict) =>
        conflict.Names.Select(n => folders.RelativePath(conflict.Kind, n)).ToList();

    public string? RepositoryRoot(string folder) => Directory.Exists(folder) ? git.RepositoryRoot(folder) : null;

    /// <summary>套用後 commit 資料夾內的檔案。</summary>
    /// <exception cref="NotInGitRepositoryException"/>
    /// <exception cref="GitCommandException"/>
    public GitCommitResult ApplyAndCommit(ApplyPlan plan, string message)
    {
        if (!git.IsInRepository(plan.Folder))
        {
            throw new NotInGitRepositoryException(plan.Folder);
        }

        Apply(plan);
        return git.Commit(plan.Folder, message);
    }

    private static bool Exists(DatabaseSchema schema, SchemaObjectKind kind, string name) => kind switch
    {
        SchemaObjectKind.Table => schema.Tables.Any(t => t.Name == name),
        SchemaObjectKind.View => schema.Views.Any(o => o.Name == name),
        SchemaObjectKind.Procedure => schema.Procedures.Any(o => o.Name == name),
        SchemaObjectKind.Function => schema.Functions.Any(o => o.Name == name),
        SchemaObjectKind.Trigger => schema.Triggers.Any(o => o.Name == name),
        SchemaObjectKind.Package => schema.Packages.Any(o => o.Name == name),
        SchemaObjectKind.Sequence => schema.Sequences.Any(o => o.Name == name),
        _ => schema.Types.Any(o => o.Name == name),
    };
}
