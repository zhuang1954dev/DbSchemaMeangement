# 專案 Schema

- 涉及模組：Application, Infrastructure.Files, Infrastructure.SqlServer, Infrastructure.Oracle, App
- 原型：[browse.html](../prototype/browse.html)

## 規格

### 入口

- 側邊欄 PROJECT 區第一項「專案 Schema」。
- 「從資料庫建立基準版 YAML」：YAML 資料夾還沒有 schema 時，顯示在提示下方。

### 行為

- 畫面和比對第二步相同的樹狀與明細，不含差異相關的呈現（差異標籤、勾選框、基準／目標對照、統計數字、方向說明、差異類型篩選、「全選」「取消」），不顯示頁面標題與說明。
- 上方工具列：搜尋（比對名稱與內容，不分大小寫）、物件類型篩選（全部物件、Table、View、Procedure、Function、Trigger、Type）、「展開」「收合」。
- 左側樹依「物件類型 → 物件 → 分類 → 子項」分層：
  - 物件類型後寫出物件數，例如「Table 3 個物件」；沒有物件的類型不列出。沒有符合搜尋或篩選的物件時顯示「沒有符合條件的物件」。
  - 物件依名稱排序，名稱不顯示 schema（例如 `dbo.Customer` 顯示為 `Customer`），滑鼠移上去顯示完整名稱。
  - table 的分類為 Columns、Keys、Indexes、Constraints，分類後寫出子項數，沒有子項的分類不列出；key 與 constraint 名稱後註明種類，例如「FK_Orders_Customer（Foreign Key）」「DF_Orders_Status（Default）」。
  - 進入時全部收合，只看得到物件類型；「展開」只展開到物件，「收合」全部收合到物件類型。整列都可以點：按物件類型或分類那一列的任何位置展開或收合；按物件或子項那一列的任何位置顯示明細；按物件前的 ▸ 展開或收合物件。
- 右側明細：沒有選取時顯示「選取左側的項目查看明細」。選取的項目上底色，明細標題為「類型  名稱」，例如「Column  Email」「Table  dbo.Customer」：
  - 子項：「屬性｜值」表，例如 Email：dbType `nvarchar`、Nullable `NULL`。
  - table：列出每個欄位的 Column、Type、Nullable、Key。Type 為原始型別加上長度或精度，例如 `nvarchar(100)`、`decimal(18,2)`；Nullable 為 `Yes`／`No`；Key 為 `PK`（primary key 的欄位）、`FK`（foreign key 的欄位）、兩者都是時為 `PK, FK`，都不是時為 `-`。
  - view、stored procedure、function、trigger、type：完整定義，附行號。
  - 文字不換行，超過寬度時可以左右捲動。
- 明細標題列有「在新視窗開啟」，行為同比對第二步；離開專案 Schema 頁時，明細視窗自動關閉。

#### 情境：無法瀏覽
- 前提：沒有選擇專案、專案沒有設定 YAML 資料夾，或 YAML 資料夾沒有 schema。
- 操作：按側邊欄的「專案 Schema」。
- 結果：不顯示物件清單，改顯示原因：
  - 沒有選擇專案：「尚未選擇專案」。
  - 沒有設定 YAML 資料夾：「專案沒有設定 YAML 資料夾，請到「專案設定」設定」。
  - YAML 資料夾沒有 `database.yaml`：「YAML 資料夾還沒有 schema。請以資料庫為基準、專案 YAML 為目標進行比對，把結構存進 YAML。」下方顯示「或直接從資料庫建立基準版 YAML：」與「從資料庫建立基準版 YAML」按鈕。
  - 讀取失敗：「無法讀取 YAML 資料夾：<錯誤訊息>」。

#### 情境：從資料庫建立基準版 YAML
- 前提：專案 YAML 資料夾還沒有 schema。
- 操作：按「從資料庫建立基準版 YAML」，選專案的資料庫連線（例如「ERP Production · SQL Server」），輸入密碼，按「建立」。工具開啟後已經輸入過這個連線的密碼時，顯示「✓ 已輸入 <連線> 的密碼（工具開著期間記住）」，不必再輸入；按「重新輸入」可以改密碼。
- 結果：讀取資料庫結構，存到專案 YAML 資料夾，關閉視窗並顯示物件清單。

#### 情境：建立基準版 YAML 失敗
- 前提：連線失敗，或選的連線是還不能讀取 schema 的資料庫（MySQL/MariaDB、PostgreSQL）。
- 操作：按「建立」。
- 結果：視窗不關閉，在「建立」上方顯示錯誤訊息，例如「尚未支援讀取這種資料庫的 schema」；YAML 資料夾不寫入任何檔案。連線失敗時，記住的密碼一併清除。

## 限制

- 資料夾已經有 schema 時，不提供「從資料庫建立基準版 YAML」。
