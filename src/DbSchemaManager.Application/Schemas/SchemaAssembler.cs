using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Schemas;

public static class SchemaAssembler
{
    /// <summary>物件與子項依名稱（ordinal）排序，欄位與索引欄位依順序排列，讓相同的資料庫每次讀出相同的結果。</summary>
    public static DatabaseSchema Build(DatabaseKind kind, SchemaRows rows)
    {
        var tables = rows.Columns
            .GroupBy(c => c.Table)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => BuildTable(kind, g.Key, g.OrderBy(c => c.Ordinal).ToList(), rows))
            .ToList();

        return new DatabaseSchema(
            kind,
            Tables: tables,
            Views: rows.Views.OrderBy(r => r.Name, StringComparer.Ordinal).Select(r => new View(r.Name, r.Definition)).ToList(),
            Procedures: rows.Procedures.OrderBy(r => r.Name, StringComparer.Ordinal).Select(r => new StoredProcedure(r.Name, r.Definition)).ToList(),
            Functions: rows.Functions.OrderBy(r => r.Name, StringComparer.Ordinal).Select(r => new Function(r.Name, r.Definition)).ToList(),
            Triggers: rows.Triggers.OrderBy(r => r.Name, StringComparer.Ordinal).Select(r => new Trigger(r.Name, r.Definition)).ToList(),
            Types: rows.Types.OrderBy(r => r.Name, StringComparer.Ordinal).Select(r => new UserType(r.Name, r.Definition)).ToList(),
            Packages: rows.Packages.OrderBy(r => r.Name, StringComparer.Ordinal).Select(r => new Package(r.Name, r.Definition)).ToList(),
            Sequences: rows.Sequences.OrderBy(r => r.Name, StringComparer.Ordinal).Select(r => new Sequence(r.Name, r.Definition)).ToList())
        {
            TypeDependencies = rows.TypeDependencies,
        };
    }

    private static Table BuildTable(DatabaseKind kind, string name, List<ColumnRow> columns, SchemaRows rows)
    {
        var primaryKey = rows.PrimaryKeys
            .Where(r => r.Table == name)
            .GroupBy(r => r.ConstraintName)
            .Select(g => new PrimaryKey(g.Key, g.OrderBy(r => r.Ordinal).Select(r => r.Column).ToList(), g.First().IsNonClustered))
            .FirstOrDefault();

        var indexes = rows.Indexes
            .Where(r => r.Table == name)
            .GroupBy(r => r.IndexName)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g =>
            {
                var ordered = g.Where(r => !r.IsIncluded).OrderBy(r => r.Ordinal).ToList();
                return new TableIndex(
                    g.Key,
                    ordered.Select(r => r.Column).ToList(),
                    ordered[0].IsUnique,
                    ordered.Where(r => r.IsDescending).Select(r => r.Column).ToList(),
                    ordered[0].IsClustered,
                    ordered[0].Filter,
                    g.Where(r => r.IsIncluded).OrderBy(r => r.Ordinal).Select(r => r.Column).ToList());
            })
            .ToList();

        var foreignKeys = rows.ForeignKeys
            .Where(r => r.Table == name)
            .GroupBy(r => r.ConstraintName)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g =>
            {
                var ordered = g.OrderBy(r => r.Ordinal).ToList();
                return new ForeignKey(
                    g.Key,
                    ordered.Select(r => r.Column).ToList(),
                    ordered[0].ReferencedTable,
                    ordered.Select(r => r.ReferencedColumn).ToList(),
                    ordered[0].OnDelete,
                    ordered[0].OnUpdate);
            })
            .ToList();

        var uniques = rows.UniqueConstraints
            .Where(r => r.Table == name)
            .GroupBy(r => r.ConstraintName)
            .Select(g => new TableConstraint(
                g.Key, ConstraintKind.Unique, g.OrderBy(r => r.Ordinal).Select(r => r.Column).ToList()));

        var expressions = rows.ExpressionConstraints
            .Where(r => r.Table == name)
            .Select(r => new TableConstraint(
                r.Name, r.Kind, r.Column is null ? [] : [r.Column], r.Expression));

        var constraints = uniques.Concat(expressions)
            .OrderBy(c => c.Kind)
            .ThenBy(c => c.Name, StringComparer.Ordinal)
            .ToList();

        return new Table(
            name,
            columns.Select(c => new Column(
                c.Name,
                ColumnTypeMapper.Map(kind, c.DbType, c.Length, c.Precision, c.Scale),
                c.IsNullable,
                string.IsNullOrEmpty(c.Description) ? null : c.Description,
                c.Identity,
                c.Computed)).ToList(),
            primaryKey,
            indexes,
            foreignKeys,
            constraints);
    }
}
