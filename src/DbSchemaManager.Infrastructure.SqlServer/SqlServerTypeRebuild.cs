using DbSchemaManager.Application.Sql;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Infrastructure.SqlServer;

public sealed partial class SqlServerSqlGenerator
{
    /// <summary>
    /// SQL Server 不能修改 Type，有物件使用時也不能刪除：先刪除使用它的物件與 Type，再依相反順序重建並加回授權（ADR 0009）。
    /// </summary>
    private sealed partial class Run
    {
        /// <param name="Lead">寫出全部語句的項目；其他收集項目只註明已併入。</param>
        private sealed record TypeRebuild(SchemaDifference Lead, IReadOnlyList<ObjectRef> DropOrder);

        private IReadOnlyList<TypeRebuild>? _rebuilds;

        private IReadOnlyList<TypeRebuild> Rebuilds => _rebuilds ??= FindRebuilds();

        protected override string? MergedInto(SchemaDifference d) =>
            d.Kind != DifferenceKind.Added && d.ManualReason is null
            && Rebuilds.FirstOrDefault(r => r.DropOrder.Contains(RefOf(d))) is { } rebuild && rebuild.Lead != d
                ? $"已併入 Type {rebuild.Lead.ObjectName} 的語句"
                : null;

        private IReadOnlyList<SqlStatement> TypeSql(SchemaDifference d)
        {
            if (TargetSchema.TypeDependencies is not { } dependencies)
            {
                if (d.Kind == DifferenceKind.Modified)
                {
                    Warn(CollectionSqlService.UnknownTypeUsers);
                }

                return RebuildSql([RefOf(d)], d, new TypeDependencies([]));
            }

            if (d.ManualReason is not null)
            {
                Comment($"執行前要先處理：{ListOf(dependencies.BlockersOf(RefOf(d)))}");
                Comment("table 的欄位要先改成其他型別（computed column 要先移除），重建 Type 後再改回來");
                return RebuildSql(dependencies.DropOrder([RefOf(d)]).Where(dependencies.CanRebuild).ToList(), d, dependencies);
            }

            if (Rebuilds.FirstOrDefault(r => r.Lead == d) is not { } rebuild)
            {
                return RebuildSql([RefOf(d)], d, dependencies);
            }

            var others = rebuild.DropOrder.Where(o => Collected(o, d) is null).ToList();
            if (others.Count > 0)
            {
                Warn(CollectionSqlService.RebuiltWithType + ListOf(others));
            }

            return RebuildSql(rebuild.DropOrder, d, dependencies);
        }

        /// <summary>
        /// 收集的 Type 各自要重建的物件；有共同的物件時合併成一次，避免重複刪除重建。刪除 Type 時不會重建使用它的物件，
        /// 所以使用它的物件都有收集時才一起處理。
        /// </summary>
        private IReadOnlyList<TypeRebuild> FindRebuilds()
        {
            if (Cross || TargetSchema.TypeDependencies is not { } dependencies)
            {
                return [];
            }

            var groups = new List<(List<SchemaDifference> Types, HashSet<ObjectRef> Objects)>();
            foreach (var type in Items.Where(i => i is { ObjectKind: SchemaObjectKind.Type, ManualReason: null, Kind: not DifferenceKind.Added }))
            {
                var objects = dependencies.DropOrder([RefOf(type)]).ToHashSet();
                if (type.Kind == DifferenceKind.Removed && objects.Any(o => Collected(o, type) is null))
                {
                    continue;
                }

                var types = new List<SchemaDifference>();
                foreach (var group in groups.Where(g => g.Objects.Overlaps(objects)).ToList())
                {
                    groups.Remove(group);
                    types.AddRange(group.Types);
                    objects.UnionWith(group.Objects);
                }

                groups.Add(([.. types, type], objects));
            }

            return groups.Select(g => new TypeRebuild(g.Types[0], dependencies.DropOrder(g.Types.Select(RefOf)))).ToList();
        }

        private IReadOnlyList<SqlStatement> RebuildSql(
            IReadOnlyList<ObjectRef> dropOrder, SchemaDifference lead, TypeDependencies dependencies) =>
            [.. dropOrder.Select(Drop), .. dropOrder.Reverse().SelectMany(o => Create(o, Collected(o, lead), dependencies))];

        /// <summary>由工具執行的收集項目中，這個物件的項目；<paramref name="lead"/> 需手動處理時也包含它自己。</summary>
        private SchemaDifference? Collected(ObjectRef item, SchemaDifference lead) =>
            RefOf(lead) == item ? lead
                : Items.FirstOrDefault(i => i.ManualReason is null && i.Kind != DifferenceKind.Added && RefOf(i) == item);

        private static ObjectRef RefOf(SchemaDifference d) => d.ChildKind is null or SchemaChildKind.Definition
            ? new ObjectRef(d.ObjectKind, d.ObjectName)
            : new ObjectRef(d.ObjectKind, d.ObjectName, d.ChildKind, d.ChildName);

        private static string ListOf(IEnumerable<ObjectRef> objects) => string.Join("、", objects.Select(o => o.DisplayName));

        private SqlStatement Drop(ObjectRef item) => item.ChildKind == SchemaChildKind.Constraint
            ? DropConstraint(item.ChildName!, TableName(item.Name))
            : Statement($"DROP {Keyword(item.Kind)} {ObjectName(item.Name)};");

        /// <summary>有收集時用基準的定義，否則用目標原本的定義；收集的是刪除時不重建。</summary>
        private IEnumerable<SqlStatement> Create(ObjectRef item, SchemaDifference? collected, TypeDependencies dependencies)
        {
            if (collected?.Kind == DifferenceKind.Removed)
            {
                return [];
            }

            if (item.ChildKind == SchemaChildKind.Constraint)
            {
                var table = (collected is null ? TargetSchema : BaseSchema).Tables.First(t => t.Name == item.Name);
                return [AddConstraint(table.Constraints.First(c => c.Name == item.ChildName), TableName(item.Name))];
            }

            var create = Statement((collected?.BaseText ?? TargetDefinition(item)).Trim());
            return
            [
                .. WithSettings(create, collected is null ? dependencies.Settings.FirstOrDefault(s => s.Object == item) : null),
                .. dependencies.Permissions.Where(p => p.Object == item).Select(PermissionSql),
            ];
        }

        /// <summary>原本以 OFF 建立的程式物件，重建時使用相同的設定，之後改回連線預設的 ON。</summary>
        private static IEnumerable<SqlStatement> WithSettings(SqlStatement create, ModuleSettings? settings)
        {
            var names = new List<string>();
            if (settings is { AnsiNulls: false })
            {
                names.Add("ANSI_NULLS");
            }

            if (settings is { QuotedIdentifier: false })
            {
                names.Add("QUOTED_IDENTIFIER");
            }

            return names.Count == 0 ? [create]
                : [Statement($"SET {string.Join(", ", names)} OFF;"), create, Statement($"SET {string.Join(", ", names)} ON;")];
        }

        private static SqlStatement PermissionSql(ObjectPermission p) => Statement(
            $"{(p.State == PermissionState.Deny ? "DENY" : "GRANT")} {p.Permission}{(p.Column is null ? "" : $" ({Quote(p.Column)})")} " +
            $"ON {(p.Object.Kind == SchemaObjectKind.Type ? "TYPE::" : "")}{ObjectName(p.Object.Name)} TO {Quote(p.Grantee)}" +
            $"{(p.State == PermissionState.GrantWithGrantOption ? " WITH GRANT OPTION" : "")};");

        private string TargetDefinition(ObjectRef item) => item.Kind switch
        {
            SchemaObjectKind.View => TargetSchema.Views.First(o => o.Name == item.Name).Definition,
            SchemaObjectKind.Procedure => TargetSchema.Procedures.First(o => o.Name == item.Name).Definition,
            SchemaObjectKind.Function => TargetSchema.Functions.First(o => o.Name == item.Name).Definition,
            SchemaObjectKind.Type => TargetSchema.Types.First(o => o.Name == item.Name).Definition,
            _ => throw new InvalidOperationException($"不支援重建：{item.Kind}"),
        };
    }
}
