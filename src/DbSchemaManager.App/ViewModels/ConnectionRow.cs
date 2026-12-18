using DbSchemaManager.Application.Settings;

namespace DbSchemaManager.App.ViewModels;

public sealed record ConnectionRow(ConnectionSettings Settings)
{
    public string KindLabel => DatabaseKindOption.LabelOf(Settings.Kind);
}
