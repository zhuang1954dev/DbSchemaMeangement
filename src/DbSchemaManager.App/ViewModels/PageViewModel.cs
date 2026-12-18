using CommunityToolkit.Mvvm.ComponentModel;

namespace DbSchemaManager.App.ViewModels;

public abstract class PageViewModel : ObservableObject
{
    public abstract string Title { get; }
}
