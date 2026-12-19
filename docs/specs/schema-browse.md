# 瀏覽 Schema

- 涉及模組：Application, Infrastructure.Files, App
- 原型：[browse.html](../prototype/browse.html)

## 規格

### 入口

- 首頁的「瀏覽 Schema」任務卡。

### 行為

- 讀取目前專案的 YAML 資料夾，左側「資料庫物件」依物件類型分組列出：Tables、Views、Procedures、Functions、Triggers、Types，類型後面寫出數量，例如 `Tables (24)`；沒有物件的類型也列出，數量為 0。
- 物件依名稱排序，名稱不顯示 schema（例如 `dbo.Customer` 顯示為 `Customer`），滑鼠移上去顯示完整名稱。
- 按類型名稱展開或收合；進入頁面時只展開 Tables，並選取第一個 table。
- 選取的物件上底色，右側標題顯示完整名稱：
  - table：列出每個欄位的 Column、Type、Nullable、Key。Type 為原始型別加上長度或精度，例如 `nvarchar(100)`、`decimal(18,2)`；Nullable 為 `Yes`／`No`；Key 為 `PK`（primary key 的欄位）、`FK`（foreign key 的欄位）、兩者都是時為 `PK, FK`，都不是時為 `-`。
  - 其他物件：顯示「只有 table 會顯示欄位」。

#### 情境：無法瀏覽
- 前提：沒有選擇專案、專案沒有設定 YAML 資料夾，或 YAML 資料夾沒有 schema。
- 操作：按首頁的「瀏覽 Schema」。
- 結果：不顯示物件清單，改顯示原因：
  - 沒有選擇專案：「尚未選擇專案」。
  - 沒有設定 YAML 資料夾：「專案沒有設定 YAML 資料夾，請到「專案設定」設定」。
  - YAML 資料夾沒有 `database.yaml`：「YAML 資料夾還沒有 schema。請以資料庫為基準、專案 YAML 為目標進行比對，把結構存進 YAML。」
  - 讀取失敗：「無法讀取 YAML 資料夾：<錯誤訊息>」。

## 不包含

- view、stored procedure、function、trigger、type 的定義內容。
- table 的 index、foreign key 參照、constraint 明細。
