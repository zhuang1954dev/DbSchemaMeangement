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
public sealed record ApplyPlan(string Folder, DatabaseSchema? Result, IReadOnlyList<FileChange> Files, string? Error = null);

/// <summary>把收集清單套用到 YAML 資料夾，或套用到專案 YAML 後 commit（只 commit 這個資料夾內的檔案）。</summary>
public sealed class YamlApplyService(ISchemaFolderStore folders, IGitService git)
{
    /// <summary>
    /// 讀取資料夾目前的 schema，把收集項目改成基準的內容；資料夾沒有 schema 時視為與基準同種類的空 schema。
    /// 依清單順序列出異動的物件檔，同一個物件只列一次；內容與資料夾目前相同的物件不列出。
    /// </summary>
    public ApplyPlan Plan(string folder, IReadOnlyList<SchemaDifference> items, CompareResult compare)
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

        var result = SchemaApplier.Apply(baseSchema, current, items);
        var changed = SchemaComparer.Compare(result, current).Select(d => (d.ObjectKind, d.ObjectName)).ToHashSet();
        var before = Paths(current);
        var after = Paths(result);
        // 新增或移除只差大小寫的物件時，其他物件（包含沒有收集的）也可能改檔名
        var renamed = before.Where(p => after.TryGetValue(p.Key, out var path) && path != p.Value).ToList();
        var files = items
            .Select(d => (d.ObjectKind, d.ObjectName))
            .Distinct()
            .Where(o => changed.Contains(o) && renamed.All(p => p.Key != o))
            .Select(o => after.TryGetValue(o, out var path)
                ? new FileChange(path, before.ContainsKey(o) ? FileChangeKind.Modified : FileChangeKind.Added)
                : new FileChange(before[o], FileChangeKind.Deleted))
            .ToList();
        foreach (var (key, path) in renamed)
        {
            files.Add(new FileChange(path, FileChangeKind.Deleted));
            files.Add(new FileChange(after[key], FileChangeKind.Added));
        }

        return new ApplyPlan(folder, result, files);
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

    private Dictionary<(SchemaObjectKind Kind, string Name), string> Paths(DatabaseSchema schema) =>
        Enum.GetValues<SchemaObjectKind>()
            .SelectMany(kind => folders.RelativePaths(kind, Names(schema, kind)).Select(p => (Key: (kind, p.Key), p.Value)))
            .ToDictionary(p => p.Key, p => p.Value);

    private static IEnumerable<string> Names(DatabaseSchema schema, SchemaObjectKind kind) => kind switch
    {
        SchemaObjectKind.Table => schema.Tables.Select(t => t.Name),
        SchemaObjectKind.View => schema.Views.Select(o => o.Name),
        SchemaObjectKind.Procedure => schema.Procedures.Select(o => o.Name),
        SchemaObjectKind.Function => schema.Functions.Select(o => o.Name),
        SchemaObjectKind.Trigger => schema.Triggers.Select(o => o.Name),
        _ => schema.Types.Select(o => o.Name),
    };
}
