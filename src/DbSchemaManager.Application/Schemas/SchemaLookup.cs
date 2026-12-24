using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Schemas;

/// <summary>依名稱配對規則尋找 table 與 constraint；<paramref name="cross"/> 為兩邊是不同種類的資料庫。</summary>
public sealed class SchemaLookup(bool cross)
{
    public StringComparer Names { get; } = SchemaNames.Comparer(cross);

    /// <summary>先找完整名稱相同的；跨 DB 時找不到，再以不含 schema 前綴的名稱配對。</summary>
    public Table? FindTable(DatabaseSchema schema, string name)
    {
        var exact = schema.Tables.FirstOrDefault(t => Names.Equals(t.Name, name));
        if (exact is not null || !cross)
        {
            return exact;
        }

        var bare = SchemaNames.Unqualified(name);
        return schema.Tables.FirstOrDefault(t => Names.Equals(SchemaNames.Unqualified(t.Name), bare));
    }

    /// <summary>種類與名稱都和 <paramref name="d"/> 相同的 constraint。</summary>
    public TableConstraint? FindConstraint(Table table, SchemaDifference d) =>
        table.Constraints.FirstOrDefault(c => c.Kind == d.ConstraintType && Names.Equals(c.Name, d.ChildName));
}
