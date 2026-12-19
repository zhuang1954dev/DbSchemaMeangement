using DbSchemaManager.Application.Settings;

namespace DbSchemaManager.Desktop.ViewModels;

public sealed record ConnectionRow(ConnectionSettings Settings)
{
    public string KindLabel => DatabaseKindOption.LabelOf(Settings.Kind);
}
