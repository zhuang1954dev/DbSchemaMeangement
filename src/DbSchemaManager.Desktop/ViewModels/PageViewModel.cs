using CommunityToolkit.Mvvm.ComponentModel;

namespace DbSchemaManager.Desktop.ViewModels;

public abstract class PageViewModel : ObservableObject
{
    public abstract string Title { get; }
}
