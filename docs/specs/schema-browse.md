# 專案 Schema

- 涉及模組：Application, Infrastructure.Files, App
- 原型：[browse.html](../prototype/browse.html)

## 規格

### 入口

- 側邊欄 PROJECT 區第一項「專案 Schema」。

### 行為

- 畫面和比對第二步相同的樹狀與明細，不含差異相關的呈現（差異標籤、勾選框、基準／目標對照、統計數字、方向說明、差異類型篩選、「全選」「取消」），不顯示頁面標題與說明。
- 上方工具列：搜尋（比對名稱與內容，不分大小寫）、物件類型篩選（全部物件、Sequence、Table、View、Procedure、Function、Package、Trigger、Type）、「展開」「收合」。
- 左側樹依「物件類型 → 物件 → 分類 → 子項」分層，物件類型的順序與篩選相同：
  - 物件類型後寫出物件數，例如「Table 3 個物件」；沒有物件的類型不列出。沒有符合搜尋或篩選的物件時顯示「沒有符合條件的物件」。
  - 物件依名稱排序，名稱不顯示 schema（例如 `dbo.Customer` 顯示為 `Customer`），滑鼠移上去顯示完整名稱。
  - table 的分類為 Columns、Keys、Indexes、Constraints，分類後寫出子項數，沒有子項的分類不列出；key 與 constraint 名稱後註明種類，例如「FK_Orders_Customer（Foreign Key）」「DF_Orders_Status（Default）」。
  - 進入時全部收合，只看得到物件類型；「展開」只展開到物件，「收合」全部收合到物件類型。整列都可以點：按物件類型或分類那一列的任何位置展開或收合；按物件或子項那一列的任何位置顯示明細；按物件前的 ▸ 展開或收合物件。
- 右側明細：沒有選取時顯示「選取左側的項目查看明細」。選取的項目上底色，明細標題為「類型  名稱」，例如「Column  Email」「Table  dbo.Customer」：
  - 子項：「屬性｜值」表，例如 Email：dbType `nvarchar`、Nullable `NULL`、描述 `客戶電子郵件`；沒有描述時顯示 `—`。IDENTITY、運算式、PERSISTED、CLUSTERED、INCLUDE、篩選條件、NONCLUSTERED、ON DELETE、ON UPDATE 有設定時才列出，例如 IDENTITY `(1,1)`、ON DELETE `CASCADE`；使用 DESC 的 index 欄位寫成 `(OrderDate DESC)`。
  - table：列出每個欄位的 Column、Type、Nullable、Key、描述。Type 為原始型別加上長度或精度，例如 `nvarchar(100)`、`decimal(18,2)`；Nullable 為 `Yes`／`No`；Key 為 `PK`（primary key 的欄位）、`FK`（foreign key 的欄位）、兩者都是時為 `PK, FK`，都不是時為 `-`；描述為 YAML 的 `description`，沒有描述時為 `-`。
  - view、stored procedure、function、package、trigger、type、sequence：完整定義，附行號。
  - 文字不換行，超過寬度時可以左右捲動。
- 明細標題列有「在新視窗開啟」，行為同比對第二步；離開專案 Schema 頁時，明細視窗自動關閉。

#### 情境：無法瀏覽
- 前提：沒有選擇專案、專案沒有設定 YAML 資料夾，或 YAML 資料夾沒有 schema。
- 操作：按側邊欄的「專案 Schema」。
- 結果：不顯示物件清單，改顯示原因：
  - 沒有選擇專案：「尚未選擇專案」。
  - 沒有設定 YAML 資料夾：「專案沒有設定 YAML 資料夾，請到「專案設定」設定」。
  - YAML 資料夾還沒有 schema：「YAML 資料夾還沒有 schema。」
  - 讀取失敗：「無法讀取 YAML 資料夾：<錯誤訊息>」。
