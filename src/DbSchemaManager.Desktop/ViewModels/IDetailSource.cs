namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>明細視窗的內容來源：比對第二步與專案 Schema 頁。</summary>
public interface IDetailSource
{
    string DetailWindowTitle { get; }

    bool HasNoDetail { get; }

    object? Detail { get; }
}
