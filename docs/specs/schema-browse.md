# 專案 Schema

- 涉及模組：Application, Infrastructure.Files, Infrastructure.SqlServer, Infrastructure.Oracle, App
- 原型：[browse.html](../prototype/browse.html)

## 規格

### 入口

- 側邊欄 PROJECT 區第一項「專案 Schema」。
- 「從資料庫建立基準版 YAML」：YAML 資料夾還沒有 schema 時，顯示在提示下方。

### 行為

- 讀取目前專案的 YAML 資料夾，左側「資料庫物件」依物件類型分組列出：Tables、Views、Procedures、Functions、Triggers、Types，類型後面寫出數量，例如 `Tables (24)`；沒有物件的類型也列出，數量為 0。
- 物件依名稱排序，名稱不顯示 schema（例如 `dbo.Customer` 顯示為 `Customer`），滑鼠移上去顯示完整名稱。
- 按類型名稱展開或收合；進入頁面時只展開 Tables，並選取第一個 table。
- 選取的物件上底色，右側標題顯示完整名稱：
  - table：列出每個欄位的 Column、Type、Nullable、Key。Type 為原始型別加上長度或精度，例如 `nvarchar(100)`、`decimal(18,2)`；Nullable 為 `Yes`／`No`；Key 為 `PK`（primary key 的欄位）、`FK`（foreign key 的欄位）、兩者都是時為 `PK, FK`，都不是時為 `-`。
  - 其他物件：顯示「只有 table 會顯示欄位」。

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

## 不包含

- view、stored procedure、function、trigger、type 的定義內容。
- table 的 index、foreign key 參照、constraint 明細。
