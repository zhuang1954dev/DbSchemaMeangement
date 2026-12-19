using DbSchemaManager.Application.Settings;

namespace DbSchemaManager.Application.Collections;

/// <summary>比對來源的類型，對應第一步的「來源類型」。</summary>
public enum SourceType
{
    ProjectConnection,
    TempConnection,
    ProjectFolder,
    OtherFolder,
    ExportFile,
}

/// <summary>暫存清單記錄的比對來源；不含密碼。</summary>
public sealed record SavedSource
{
    public SourceType Type { get; init; }

    /// <summary>專案的連線：只記錄連線 Id，載入時使用專案目前的連線設定。</summary>
    public Guid? ConnectionId { get; init; }

    /// <summary>臨時指定的連線：記錄完整的連線設定。</summary>
    public ConnectionSettings? Connection { get; init; }

    /// <summary>其他 YAML 資料夾或匯出檔的路徑。</summary>
    public string Path { get; init; } = "";

    /// <summary>首頁「基準 → 目標」欄顯示的名稱。</summary>
    public string DisplayName { get; init; } = "";
}

/// <summary>暫存的收集清單：來源、勾選順序與隱藏狀態，以差異的識別字串記錄。</summary>
public sealed record SavedCollection
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; init; } = "";
    public SavedSource Base { get; init; } = new();
    public SavedSource Target { get; init; } = new();

    /// <summary>已勾選的差異，依收集清單的順序。</summary>
    public IReadOnlyList<string> Items { get; init; } = [];

    public IReadOnlyList<string> Hidden { get; init; } = [];
    public DateTimeOffset SavedAt { get; init; }
}

/// <summary>暫存清單存在使用者電腦的專案設定資料夾，不寫進 YAML 資料夾。</summary>
public interface ICollectionStore
{
    /// <param name="projectId">null 表示沒有選擇專案時暫存的清單。</param>
    /// <returns>依暫存時間由新到舊。</returns>
    IReadOnlyList<SavedCollection> List(Guid? projectId);

    /// <summary>同一個 Id 已存在時覆蓋。</summary>
    void Save(Guid? projectId, SavedCollection collection);

    void Delete(Guid? projectId, Guid collectionId);
}
