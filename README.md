# DbSchemaManager

管理與比對 SQL Server、MySQL/MariaDB、PostgreSQL、Oracle schema 的 Avalonia 桌面工具。

## 功能

### 專案

- 建立專案：側邊欄專案卡片按「切換專案」→「＋ 新增專案」，輸入專案名稱與 YAML 資料夾（可按「瀏覽…」選擇）；資料夾不存在時自動建立。
- 切換專案：側邊欄專案卡片按「切換專案」，從下拉選單選擇；目前專案前有 ✓。
- 修改、刪除專案：側邊欄「專案設定」，修改後按「儲存設定」（YAML 資料夾不存在時自動建立）；按「刪除專案」並確認後刪除（不會刪除 YAML 資料夾內的檔案）。
- 專案清單與連線設定存在使用者電腦的設定檔（Windows 為 `%APPDATA%\DbSchemaManager\settings.json`）。

### 資料庫連線

- 新增、編輯連線：側邊欄「資料庫連線」，按「＋ 新增連線」或該列的「編輯」，填寫連線名稱、資料庫類型與連線欄位後按「儲存設定」；欄位名稱依資料庫類型顯示該資料庫慣用的名稱（例如 SQL Server 為 Server、Login）。Port 空白時使用預設 port。Oracle 可選擇以 Service Name 或 SID 連線。SQL Server 使用自簽憑證時，勾選「信任伺服器憑證」略過憑證驗證。
- 刪除連線：按該列的「刪除」並確認。
- 測試連線：按「測試連線」；工具開啟後第一次使用該連線時要求輸入密碼，連線成功後記住到關閉工具為止。密碼不會存進設定檔。

### 比對

- 首頁按「比對並更新」：第一步為基準與目標各選一個來源（專案或臨時指定的資料庫連線、YAML 資料夾、匯出檔），資料庫與加密的匯出檔需輸入密碼；資料庫種類不同時，兩邊都必須是 YAML 資料夾或匯出檔；可按「⇄」對調，按「開始比對 →」。
- 第二步檢視差異並勾選：左側差異樹依「物件類型 → 物件 → 分類（Columns、Keys、Indexes、Constraints）→ 子項」分層，可整組勾選，節點旁寫出差在哪（例如 `Length：100 → 200`）；按名稱在右側顯示明細（子項為「屬性｜基準｜目標」表，程式物件並排顯示逐行與逐字差異）；上方工具列可搜尋、依差異類型與物件類型篩選、展開或收合全部物件。刪除 table、刪除 column 與需手動處理的項目不能勾選。
- 讀取資料庫目前只支援 SQL Server 與 Oracle。

### 畫面

- 首頁顯示「比對並更新」「瀏覽 Schema」兩張任務卡與暫存的收集清單。
- 收合側邊欄：按左下角「收合側邊欄」，只顯示圖示；重新開啟工具後維持收合狀態。

## 目前限制

- 測試連線只支援 SQL Server 與 Oracle，MySQL/MariaDB、PostgreSQL 尚未支援。
- 比對只做到第二步；尚未提供：收集清單與暫存、產生 SQL 與執行更新、套用到 YAML、Commit、瀏覽 Schema、匯出（匯出檔目前只能作為比對來源讀取）。「瀏覽 Schema」任務卡目前沒有作用，Git 設定頁只有說明文字。
- 讀取 MySQL/MariaDB、PostgreSQL 的 schema 尚未支援。

## 開發

- 需求：.NET 10 SDK
- 建置：`dotnet build`
- 測試：`dotnet test`
- 執行：`dotnet run --project src/DbSchemaManager.Desktop`
