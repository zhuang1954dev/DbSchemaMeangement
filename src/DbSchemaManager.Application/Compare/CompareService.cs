using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Compare;

/// <param name="TargetIsEmpty">目標是沒有任何物件的 YAML 資料夾：所有物件都是新增。</param>
public sealed record CompareResult(
    IReadOnlyList<SchemaDifference> Differences,
    bool TargetIsEmpty,
    DatabaseKind BaseKind,
    DatabaseKind TargetKind);

public sealed class CompareService(SchemaSourceLoader loader)
{
    /// <exception cref="ArgumentException">基準與目標是同一個來源。</exception>
    /// <exception cref="InvalidOperationException">兩邊都沒有 schema。</exception>
    public async Task<CompareResult> CompareAsync(
        SchemaSource baseSource,
        SchemaSource targetSource,
        string? basePassword,
        string? targetPassword,
        CancellationToken cancellationToken = default)
    {
        if (baseSource == targetSource)
        {
            throw new ArgumentException("基準與目標不能相同");
        }

        var baseSchema = await loader.LoadAsync(baseSource, basePassword, cancellationToken);
        var targetSchema = await loader.LoadAsync(targetSource, targetPassword, cancellationToken);
        if (baseSchema is null && targetSchema is null)
        {
            throw new InvalidOperationException("兩邊都沒有 schema 可以比對");
        }

        var targetIsEmpty = targetSource is FolderSource && (targetSchema is null || IsEmpty(targetSchema));

        // 沒有 schema 的一側視為沒有任何物件，種類與另一側相同
        baseSchema ??= new DatabaseSchema(targetSchema!.Kind);
        targetSchema ??= new DatabaseSchema(baseSchema.Kind);

        return new CompareResult(
            SchemaComparer.Compare(baseSchema, targetSchema), targetIsEmpty, baseSchema.Kind, targetSchema.Kind);
    }

    private static bool IsEmpty(DatabaseSchema schema) =>
        schema.Tables.Count + schema.Views.Count + schema.Procedures.Count
        + schema.Functions.Count + schema.Triggers.Count + schema.Types.Count == 0;
}
