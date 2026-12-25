using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Compare;

/// <param name="TargetIsEmpty">目標是沒有任何物件的 YAML 資料夾：所有物件都是新增。</param>
/// <param name="BaseSchema">基準讀到的 schema，供明細取出物件的完整內容；沒有 schema 時為空的 schema。</param>
public sealed record CompareResult(
    IReadOnlyList<SchemaDifference> Differences,
    bool TargetIsEmpty,
    DatabaseKind BaseKind,
    DatabaseKind TargetKind,
    DatabaseSchema? BaseSchema = null,
    DatabaseSchema? TargetSchema = null)
{
    public DiffDetails Details => new(BaseSchema ?? new DatabaseSchema(BaseKind), TargetSchema ?? new DatabaseSchema(TargetKind));
}

/// <summary>資料庫種類不同時，基準與目標都必須是 YAML 資料夾。</summary>
public sealed class CrossDatabaseCompareException(DatabaseKind baseKind, DatabaseKind targetKind)
    : InvalidOperationException($"資料庫種類不同（{baseKind} 對 {targetKind}）時，基準與目標都必須是 YAML 資料夾");

public sealed class CompareService(SchemaSourceLoader loader)
{
    /// <exception cref="ArgumentException">基準與目標是同一個來源。</exception>
    /// <exception cref="InvalidOperationException">兩邊都沒有 schema。</exception>
    /// <exception cref="CrossDatabaseCompareException">資料庫種類不同，且有一邊是資料庫。</exception>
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

        // 先讀 YAML 來源，種類不同時不必連線資料庫就能擋下
        if (baseSource is DatabaseSource b && targetSource is DatabaseSource t)
        {
            EnsureComparable(b.Connection.Kind, t.Connection.Kind, hasDatabase: true);
        }

        DatabaseSchema? baseSchema = null;
        DatabaseSchema? targetSchema = null;
        if (baseSource is not DatabaseSource)
        {
            baseSchema = await loader.LoadAsync(baseSource, basePassword, cancellationToken);
        }

        if (targetSource is not DatabaseSource)
        {
            targetSchema = await loader.LoadAsync(targetSource, targetPassword, cancellationToken);
        }

        var hasDatabase = baseSource is DatabaseSource || targetSource is DatabaseSource;
        if (baseSource is DatabaseSource bd && targetSchema is not null)
        {
            EnsureComparable(bd.Connection.Kind, targetSchema.Kind, hasDatabase);
        }

        if (targetSource is DatabaseSource td && baseSchema is not null)
        {
            EnsureComparable(baseSchema.Kind, td.Connection.Kind, hasDatabase);
        }

        if (baseSource is DatabaseSource)
        {
            baseSchema = await loader.LoadAsync(baseSource, basePassword, cancellationToken);
        }

        if (targetSource is DatabaseSource)
        {
            targetSchema = await loader.LoadAsync(targetSource, targetPassword, cancellationToken);
        }

        if (baseSchema is null && targetSchema is null)
        {
            throw new InvalidOperationException("兩邊都沒有 schema 可以比對");
        }

        var targetIsEmpty = targetSource is FolderSource && (targetSchema is null || IsEmpty(targetSchema));

        // 沒有 schema 的一側視為沒有任何物件，種類與另一側相同
        baseSchema ??= new DatabaseSchema(targetSchema!.Kind);
        targetSchema ??= new DatabaseSchema(baseSchema.Kind);

        // 目標是同種類的 YAML 時可以直接寫入；種類不同時只能產生 SQL
        DatabaseKind? output = targetSource is DatabaseSource || baseSchema.Kind != targetSchema.Kind ? targetSchema.Kind : null;
        return new CompareResult(
            SchemaComparer.Compare(baseSchema, targetSchema, output), targetIsEmpty, baseSchema.Kind, targetSchema.Kind,
            baseSchema, targetSchema);
    }

    private static void EnsureComparable(DatabaseKind baseKind, DatabaseKind targetKind, bool hasDatabase)
    {
        if (hasDatabase && baseKind != targetKind)
        {
            throw new CrossDatabaseCompareException(baseKind, targetKind);
        }
    }

    private static bool IsEmpty(DatabaseSchema schema) =>
        schema.Tables.Count + schema.Views.Count + schema.Procedures.Count
        + schema.Functions.Count + schema.Triggers.Count + schema.Types.Count
        + schema.Packages.Count + schema.Sequences.Count == 0;
}
