# DbSchemaManager

管理與比對 SQL Server、MySQL/MariaDB、PostgreSQL、Oracle schema 的 Avalonia 桌面工具。

## 功能

### 專案

- 建立專案：側邊欄專案卡片按「切換專案」→「＋ 新增專案」，輸入專案名稱與 YAML 資料夾（可按「瀏覽…」選擇）；資料夾不存在時自動建立。
- 切換專案：側邊欄專案卡片按「切換專案」，從下拉選單選擇；目前專案前有 ✓。每次開啟工具時都是「尚未選擇專案」，要先選擇專案。
- 從資料庫建立基準版 YAML：專案 YAML 資料夾還沒有 schema 時，在側邊欄「專案設定」的「基準版 YAML」區塊按「從資料庫建立基準版 YAML」，選資料庫連線、輸入密碼後按「建立」，讀取資料庫結構存到 YAML 資料夾。
- Git：側邊欄「專案設定」的「Git」區塊顯示 YAML 資料夾所在的 git repo；不在 repo 內時，可按「git init 並 commit」在 YAML 資料夾建立 repo 並 commit 所有檔案（YAML 資料夾要先有 schema）。
- 開啟 YAML 資料夾：側邊欄「專案設定」的 YAML 資料夾欄位旁按「開啟資料夾」，用系統的檔案總管開啟。
- 修改、刪除專案：側邊欄「專案設定」，修改後按「儲存設定」（YAML 資料夾不存在時自動建立）；按「刪除專案」並確認後刪除（不會刪除 YAML 資料夾內的檔案）。
- 專案清單、連線設定、側邊欄收合狀態與文字大小存在使用者電腦的設定檔（Windows 為 `%APPDATA%\DbSchemaManager\settings.json`）。

### 資料庫連線

- 新增、編輯連線：側邊欄「資料庫連線」，按「＋ 新增連線」或該列的「編輯」，填寫連線名稱、資料庫類型與連線欄位後按「儲存設定」；欄位名稱依資料庫類型顯示該資料庫慣用的名稱（例如 SQL Server 為 Server、Login）。Port 空白時使用預設 port。Oracle 可選擇以 Service Name 或 SID 連線。SQL Server 使用自簽憑證時，勾選「信任伺服器憑證」略過憑證驗證。
- 刪除連線：按該列的「刪除」並確認。
- 測試連線：按「測試連線」；工具開啟後第一次使用該連線時要求輸入密碼，連線成功後記住到關閉工具為止。密碼不會存進設定檔。密碼錯誤或連線失敗時（測試連線、比對、建立基準版 YAML、執行更新），密碼欄保留剛才輸入的內容。

### 比對

- 首頁按「比對並更新」：第一步為基準與目標各選「來源類型」（實際資料庫、YAML 資料夾）與「選擇來源」（專案的連線或「手動輸入...」；「目前專案 YAML」或「指定其他資料夾...」），資料庫需輸入密碼；資料庫種類不同時，兩邊都必須是 YAML 資料夾；可按「⇄」對調，按「開始比對 →」。
- 第二步檢視差異並勾選：左側差異樹依「物件類型 → 物件 → 分類（Columns、Keys、Indexes、Constraints）→ 子項」分層，可整組勾選，節點旁寫出差在哪（例如 `Length：100 → 200`、`描述：信箱 → 客戶電子郵件`）；按物件或子項那一列在右側顯示明細（子項為「屬性｜基準｜目標」表，程式物件並排顯示逐行與逐字差異）；上方工具列可搜尋、依差異類型與物件類型篩選、展開或收合（進入時全部收合，只看得到物件類型；「展開」只展開到物件）。刪除 table、刪除 column 與型別無法轉換的項目不能勾選。工具不自動執行的差異（例如既有欄位的 IDENTITY 不同、computed column 的運算式不同、index 的排序不同）標示「需手動處理」，可以勾選，在第三步取得 SQL 或操作步驟。
- 第三步收集清單：按「下一步：收集清單與執行 →」，勾選的項目依勾選順序列出；拖曳 ⠿ 或按 ↑ ↓ 調整順序，按 ✕ 移出（第二步的勾選一起取消）。清單含有需手動處理的項目時，分成「由工具執行」與「需手動處理」兩區，只能在同一區內調整順序；需手動處理的項目可按「複製 SQL」。
- 暫存收集清單：在第三步輸入名稱（留白時為「基準 → 目標」）後按「暫存清單」，保存來源、勾選與順序；暫存檔存在使用者電腦的專案設定資料夾（Windows 為 `%APPDATA%\DbSchemaManager\projects\`），不寫進 YAML 資料夾。首頁「暫存的收集清單」可按「載入」重新比對並回到第三步，或按「刪除」。
- 產生 SQL 檔案：第三步暫存清單後按「產生 SQL 檔案」，選資料庫類型（SQL Server、Oracle）與輸出方式（集中在同一個檔案，或一個項目一個檔案，例如 `001_Table_dbo.Customer_Column_Email.sql`），按「產生檔案」；需手動處理的項目一律一個項目一個檔案，另外存在 `update_<日期>_manual` 資料夾。按「對收集清單執行」右側的「SQL 預覽」開啟預覽視窗，可選「全部一起顯示」或「一個檔案一個」，有警告的檔名前標示 ⚠，可按「複製」。產生的 SQL 中物件名稱不加 schema（例如 `CREATE TABLE [Customer]`），欄位描述不同時一併產生寫入描述的語句（SQL Server 的 `MS_Description`、Oracle 的 `COMMENT ON COLUMN`），view、stored procedure 等程式物件的定義照原樣輸出。
- 執行更新：第三步暫存清單後按「執行更新」，選連線並輸入連線名稱確認後按「執行」；需手動處理的項目不會執行，結果面板列出這些項目並可各自「複製 SQL」。SQL Server 在同一個交易中執行，失敗時可「Rollback 全部」或「Commit 已成功的 N 條」（資料庫已自動 Rollback 時只顯示結果）；Oracle 的 DDL 會自動 commit，執行前顯示還原腳本預覽，失敗時可「執行還原腳本」或「保留已執行的 N 條」。
- 套用到 YAML：第三步暫存清單後按「套用到 YAML」，選 YAML 資料夾，確認異動的檔案（Added、Modified、Deleted）後按「套用」；收集項目改成基準的內容，其他內容不變。
- Commit：第三步暫存清單後按「Commit」，確認檔案與 Commit Message 後按「套用並 Commit」；套用到專案 YAML，只 commit 這個資料夾內的檔案。專案 YAML 不在 git repo 內時不能 Commit，要先到專案設定按「git init 並 commit」。
- 第三步的「警告」只針對收集清單中的項目，一個物件一個區塊，逐條列出原因（重建 Type 時會一併重建的物件、時間精度、DROP 語句、不能在交易中執行）。
- 讀取資料庫、產生 SQL 與執行更新目前只支援 SQL Server 與 Oracle。Oracle 另外支援 package 與 sequence；sequence 只比對是否存在，不比對目前號碼與設定，新增時從最小值開始。
- SQL Server 修改 Type（alias type、table type）時刪除並重建，使用它的 procedure、function、view、table type 與 constraint 也會一併重建並加回授權；table 的欄位使用時標示「需手動處理」。
- Oracle 修改 Type 時刪除並重建，加回授權；table 或其他 Type 使用時標示「需手動處理」。

### 專案 Schema

- 側邊欄按「專案 Schema」：和比對第二步相同的樹狀與明細，左側依「物件類型 → 物件 → 分類（Columns、Keys、Indexes、Constraints）→ 子項」列出專案 YAML 資料夾的內容；上方工具列可搜尋名稱與內容、依物件類型篩選、展開或收合。右側明細：子項為「屬性｜值」表，table 為 Column、Type、Nullable、Key、描述，程式物件為附行號的完整定義；可按「在新視窗開啟」。

### 畫面

- 首頁顯示「比對並更新」任務卡與暫存的收集清單。
- 收合側邊欄：按左下角「收合側邊欄」，只顯示圖示；重新開啟工具後維持收合狀態。
- 文字大小：頁尾右側按「−」「＋」或拖曳滑桿，一次 1%，範圍 10%～100%，只改變字體大小；快捷鍵 `Ctrl +`、`Ctrl -`、`Ctrl 0`（恢復 100%）。重新開啟工具後維持上次的文字大小。

## 目前限制

- 測試連線只支援 SQL Server 與 Oracle，MySQL/MariaDB、PostgreSQL 尚未支援。
- 產生 SQL 與執行更新尚未支援 MySQL/MariaDB、PostgreSQL。
- 讀取 MySQL/MariaDB、PostgreSQL 的 schema 尚未支援。

## 開發

- 需求：.NET 10 SDK
- 建置：`dotnet build`
- 測試：`dotnet test`
- 執行：`dotnet run --project src/DbSchemaManager.Desktop`
