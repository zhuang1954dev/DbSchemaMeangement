using CommunityToolkit.Mvvm.ComponentModel;

namespace DbSchemaManager.Desktop.ViewModels;

public abstract class PageViewModel : ObservableObject
{
    public abstract string Title { get; }

    /// <summary>true 時頁面高度填滿視窗、不由外層捲動，讓頁面內的清單自己捲動並虛擬化。</summary>
    public virtual bool FillsHeight => false;
}
