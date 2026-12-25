using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Domain.Compare;

/// <summary>
/// 把收集的差異套用到目標的 schema：新增、修改的項目改成基準的內容，刪除的子項（index、key、constraint）與程式物件從目標移除；
/// 沒有收集的差異維持目標原本的內容。基準與目標必須是同一種資料庫。
/// </summary>
public static class SchemaApplier
{
    /// <exception cref="ArgumentException">基準與目標的資料庫種類不同。</exception>
    /// <exception cref="InvalidOperationException">項目是刪除 table、column、sequence，或型別無法轉換。</exception>
    public static DatabaseSchema Apply(DatabaseSchema baseSchema, DatabaseSchema target, IEnumerable<SchemaDifference> items)
    {
        if (baseSchema.Kind != target.Kind)
        {
            throw new ArgumentException("基準與目標的資料庫種類不同，不能套用");
        }

        var tables = target.Tables.ToList();
        var views = target.Views.ToList();
        var procedures = target.Procedures.ToList();
        var functions = target.Functions.ToList();
        var triggers = target.Triggers.ToList();
        var types = target.Types.ToList();
        var packages = target.Packages.ToList();
        var sequences = target.Sequences.ToList();

        foreach (var d in items)
        {
            if (d.Restriction != DifferenceRestriction.None)
            {
                throw new InvalidOperationException($"不能套用的項目：{d.ObjectName}");
            }

            switch (d.ObjectKind)
            {
                case SchemaObjectKind.Table:
                    ApplyTable(baseSchema, tables, d);
                    break;
                case SchemaObjectKind.View:
                    ApplyProgram(views, baseSchema.Views, d, v => v.Name);
                    break;
                case SchemaObjectKind.Procedure:
                    ApplyProgram(procedures, baseSchema.Procedures, d, v => v.Name);
                    break;
                case SchemaObjectKind.Function:
                    ApplyProgram(functions, baseSchema.Functions, d, v => v.Name);
                    break;
                case SchemaObjectKind.Trigger:
                    ApplyProgram(triggers, baseSchema.Triggers, d, v => v.Name);
                    break;
                case SchemaObjectKind.Package:
                    ApplyProgram(packages, baseSchema.Packages, d, v => v.Name);
                    break;
                case SchemaObjectKind.Sequence:
                    ApplyProgram(sequences, baseSchema.Sequences, d, v => v.Name);
                    break;
                default:
                    ApplyProgram(types, baseSchema.Types, d, v => v.Name);
                    break;
            }
        }

        return target with
        {
            Tables = tables,
            Views = views,
            Procedures = procedures,
            Functions = functions,
            Triggers = triggers,
            Types = types,
            Packages = packages,
            Sequences = sequences,
        };
    }

    private static void ApplyProgram<T>(List<T> target, IReadOnlyList<T> source, SchemaDifference d, Func<T, string> name)
    {
        var index = target.FindIndex(x => name(x) == d.ObjectName);
        if (d.Kind == DifferenceKind.Removed)
        {
            if (index >= 0)
            {
                target.RemoveAt(index);
            }

            return;
        }

        var item = source.First(x => name(x) == d.ObjectName);
        if (index >= 0)
        {
            target[index] = item;
        }
        else
        {
            target.Add(item);
        }
    }

    private static void ApplyTable(DatabaseSchema baseSchema, List<Table> tables, SchemaDifference d)
    {
        var baseTable = baseSchema.Tables.FirstOrDefault(t => t.Name == d.ObjectName);
        var index = tables.FindIndex(t => t.Name == d.ObjectName);
        if (d.ChildKind is null)
        {
            // 整個 table 新增（刪除 table 不支援，已在前面擋下）
            if (index >= 0)
            {
                tables[index] = baseTable!;
            }
            else
            {
                tables.Add(baseTable!);
            }

            return;
        }

        var table = tables[index];
        tables[index] = d.ChildKind switch
        {
            SchemaChildKind.Column => table with { Columns = SetColumn(baseTable!, table.Columns, d.ChildName!, d.Part) },
            SchemaChildKind.PrimaryKey => table with { PrimaryKey = d.Kind == DifferenceKind.Removed ? null : baseTable!.PrimaryKey },
            SchemaChildKind.Index => table with { Indexes = Set(table.Indexes, baseTable?.Indexes, d.Kind, d.ChildName!, i => i.Name) },
            SchemaChildKind.ForeignKey => table with { ForeignKeys = Set(table.ForeignKeys, baseTable?.ForeignKeys, d.Kind, d.ChildName!, f => f.Name) },
            _ => table with
            {
                Constraints = Set(table.Constraints, baseTable?.Constraints, d.Kind, $"{d.ConstraintType}|{d.ChildName}", c => $"{c.Kind}|{c.Name}"),
            },
        };
    }

    /// <summary>新增的 column 放在基準中前一個 column 之後；目標沒有那個 column 時往前找，都沒有時放在最前面。</summary>
    private static List<Column> SetColumn(Table baseTable, IReadOnlyList<Column> current, string name, ColumnPart? part)
    {
        var columns = current.ToList();
        var column = baseTable.Columns.First(c => c.Name == name);
        var index = columns.FindIndex(c => c.Name == name);
        if (index >= 0)
        {
            columns[index] = part switch
            {
                ColumnPart.Identity => columns[index] with { Identity = column.Identity },
                ColumnPart.Expression => columns[index] with
                {
                    Computed = column.Computed, DataType = column.DataType, IsNullable = column.IsNullable,
                },
                ColumnPart.Description or ColumnPart.Type => column with
                {
                    Identity = columns[index].Identity,
                    Computed = columns[index].Computed,
                    DataType = part == ColumnPart.Type ? column.DataType : columns[index].DataType,
                    IsNullable = part == ColumnPart.Type ? column.IsNullable : columns[index].IsNullable,
                },
                _ => column,
            };
            return columns;
        }

        var position = 0;
        foreach (var previous in baseTable.Columns.TakeWhile(c => c.Name != name).Reverse())
        {
            var at = columns.FindIndex(c => c.Name == previous.Name);
            if (at >= 0)
            {
                position = at + 1;
                break;
            }
        }

        columns.Insert(position, column);
        return columns;
    }

    private static List<T> Set<T>(IReadOnlyList<T> current, IReadOnlyList<T>? source, DifferenceKind kind, string key, Func<T, string> keyOf)
    {
        var list = current.ToList();
        var index = list.FindIndex(x => keyOf(x) == key);
        if (kind == DifferenceKind.Removed)
        {
            if (index >= 0)
            {
                list.RemoveAt(index);
            }

            return list;
        }

        var item = source!.First(x => keyOf(x) == key);
        if (index >= 0)
        {
            list[index] = item;
        }
        else
        {
            list.Add(item);
        }

        return list;
    }
}
