# 產生 SQL 與執行更新

- 涉及模組：Application, Infrastructure.SqlServer, Infrastructure.Oracle, Infrastructure.Files, App
- 原型：[compare.html](../prototype/compare.html) 第三步（`collection-actions.js`）

## 規格

### 入口

- 比對第三步「對收集清單執行」的「產生 SQL 檔案」「執行更新」。
- 比對第三步「對收集清單執行」標題列右側的「SQL 預覽」；收集清單是空的時不能按。

### 行為

- 依收集清單的順序產生 SQL，每個項目一段，段首以註解寫出項目：子項為 `物件.子項`，整個 table 與程式物件只寫物件名稱，例如 `-- dbo.Customer.Email`、`-- dbo.OrderHistory`、`-- dbo.vCustomer`。「SQL 預覽」視窗顯示這份內容，按「複製」複製到剪貼簿，按「關閉」關閉視窗。
- 產生的 SQL 中，物件名稱不加 schema，SQL 預覽、SQL 檔案、執行更新都適用，例如 `CREATE TABLE [dbo].[Customer_x]` 產生為 `CREATE TABLE [Customer_x]`；view、stored procedure、function、package、trigger、type、sequence 的定義照原樣輸出。段首註解、警告與檔名保留 schema，例如 `-- dbo.Customer.Email`、`001_Table_dbo.Customer_Column_Email.sql`（[ADR 0006](../adr/0006-sql-without-schema.md)）。
- 預覽與執行更新使用目標的資料庫種類產生 SQL；目標的種類還不能產生 SQL 時，預覽改用第一個可以產生的種類（依 SQL Server、Oracle 的順序）。
- 不產生 DROP TABLE、TRUNCATE TABLE、DROP COLUMN（[ADR 0001](../adr/0001-no-drop-in-update-sql.md)）；刪除 table、刪除 column 的差異不能勾選。
- 跨 DB（只有 YAML 對 YAML）時，只有 table 依 `type` 換算成目標型別；`type` 為 `other` 的 column 標成「無法轉換」，不能勾選。view、stored procedure、function、package、trigger、type、sequence 照來源的原始定義原樣輸出，不翻譯。
- 跨 DB 換算時間型別時，第三步的警告在該物件列出「時間精度可能改變」。
- 同一批新增的 column 與它的 default constraint 併成一條語句（例如 `ADD [Status] int NOT NULL DEFAULT 0`）；default constraint 那一項的 SQL 段只寫「-- 已併入新增欄位 Status 的語句」。
- 欄位描述與欄位在同一段 SQL：新增 table、新增欄位時，在建立語句之後寫入描述；修改欄位時，描述不同才寫入。只有描述不同時，只產生寫入描述的語句，不產生 `ALTER COLUMN`／`MODIFY`；基準沒有描述時，清除目標的描述（[ADR 0007](../adr/0007-column-description-in-schema.md)）。
  - SQL Server：以 `sys.sp_addextendedproperty`、`sp_updateextendedproperty`、`sp_dropextendedproperty` 寫入 `MS_Description`，schema 為連線帳號的預設 schema（`SCHEMA_NAME()`）。
  - Oracle：例如 `COMMENT ON COLUMN "CUSTOMER"."EMAIL" IS '客戶電子郵件'`；清除時為 `IS ''`。
- 新增 table、欄位、index、foreign key 時，SQL 包含來源的設定，例如 SQL Server 的 `[Id] int IDENTITY(1, 1) NOT NULL`、`[Amount] AS ([Qty]*[Price]) PERSISTED`、`CREATE CLUSTERED INDEX … ([OrderDate] DESC)`、`CREATE INDEX … ([CustomerId]) INCLUDE ([OrderDate], [Amount]) WHERE …`、`ON DELETE CASCADE ON UPDATE CASCADE`；Oracle 的 `"ID" NUMBER(10) GENERATED ALWAYS AS IDENTITY (START WITH 1 INCREMENT BY 1) NOT NULL`、`GENERATED ALWAYS AS (…) VIRTUAL`。
- SQL Server 的 computed column 只有 PERSISTED 不同時，只產生 `ALTER COLUMN [Amount] ADD PERSISTED` 或 `DROP PERSISTED`。
- 「需手動處理」的項目只產生 SQL 或操作步驟，「執行更新」不執行，Oracle 的還原腳本也不包含（[ADR 0008](../adr/0008-manual-sql-not-executed.md)）。不論比對的目標是資料庫或 YAML，都依要產生的資料庫種類判斷。哪些情況需手動處理見 [schema-compare.md](schema-compare.md)；第一行寫 `-- 需手動處理：<原因>`，產生的內容如下：
  - SQL Server 的 IDENTITY 不同：只有註解，寫出在 SSMS 修改的步驟。
  - SQL Server 的運算式不同，以及 SQL Server、Oracle 的一般欄位與 computed column（virtual column）互換：`DROP COLUMN` 與 `ADD` 都是註解，確認後取消註解再執行。欄位被 index、key 或 constraint 使用時，註解列出要先移除的項目。
  - index、primary key、foreign key：移除再建立，保留原本的設定。
  - Oracle 的 IDENTITY 增量不同：`MODIFY ("ID" GENERATED ALWAYS AS IDENTITY (INCREMENT BY 10))`；移除 IDENTITY：`MODIFY ("ID" DROP IDENTITY)`，基準是 `NOT NULL` 時再加一句 `MODIFY ("ID" NOT NULL)`，因為 Oracle 會一併移除 `NOT NULL`。
  - Oracle 的 IDENTITY 起始值不同：語句是註解，並註明會重新編號；一般欄位改成 IDENTITY：只有註解，寫出重建 table 的步驟。
  - Oracle 的 virtual column 運算式不同：`MODIFY`，使用新的運算式。
  - 跨資料庫種類新增 table 或欄位：換算後的語句；不能換算的設定以註解列出，例如「IX_Open：Oracle 沒有篩選條件 ([Status]=(1))，改為包含全部資料的 index」。
  - SQL Server 的 Type：`DROP TYPE` 與 `CREATE TYPE`，以及使用它、可以重建的物件的刪除與重建語句；註解列出執行前要先處理的欄位或物件。
  - Oracle 的 Type：`DROP TYPE`、`CREATE OR REPLACE TYPE` 與加回授權的語句；註解列出要先移除的欄位、table 或 Type，並提醒先備份資料。
- SQL Server 修改 Type 時先 `DROP TYPE` 再 `CREATE TYPE`，並一併重建使用它的物件（[ADR 0009](../adr/0009-rebuild-type-with-dependents.md)）。例如 `dbo.P1` 使用 `dbo.Phone` 時，語句依序為 `DROP PROCEDURE [P1]`、`DROP TYPE [Phone]`、`CREATE TYPE …`、`CREATE PROCEDURE …`、`GRANT EXECUTE ON [P1] TO [AppUser]`。
  - 一併重建的物件：以參數、回傳值或輸出欄位使用 Type 的 procedure、function、view，欄位使用 Type 的 table type，以及使用這些 function 的 check、default constraint；間接使用的物件也包含在內。只在程式內容中宣告變數的物件不會擋住刪除，不重建。
  - 重建後加回原本的授權（包含 `WITH GRANT OPTION` 與 `DENY`），並保留 `ANSI_NULLS`、`QUOTED_IDENTIFIER` 的設定；extended property（例如 procedure 的描述）不會保留。
  - 以上物件也在收集清單時，用基準的定義重建，它自己的 SQL 段只寫「-- 已併入 Type dbo.Phone 的語句」；不在清單時，用目標原本的定義重建。
  - 多個 Type 有共同的使用者時，全部語句寫在清單中的第一個 Type。
  - 刪除 Type 時只產生 `DROP TYPE`；使用它的物件都在收集清單時，先刪除或改用基準的定義重建這些物件。
  - 目標是從 YAML 讀取時，不知道哪些物件使用 Type，只產生 `DROP TYPE` 與 `CREATE TYPE`。
- Oracle 修改 Type 時先 `DROP TYPE` 再建立，並加回原本的授權（包含 `WITH GRANT OPTION`），例如 `DROP TYPE "T_B"`、`CREATE OR REPLACE TYPE T_B …`、`GRANT EXECUTE ON "T_B" TO "TZ"`；不使用 `FORCE`。
  - 使用它的 procedure、function、package、trigger、view 不需要重建，下次使用時由 Oracle 自動重新編譯。
  - 執行失敗時，還原腳本改回目標原本的規格、body 與授權。
  - 目標是從 YAML 讀取時，不知道哪些物件使用 Type 與原本的授權，只產生 `DROP TYPE` 與建立的語句。
- Oracle 的 package 可以新增、修改、刪除：規格與 body 各一條語句；基準只有規格、目標有 body 時，再加一句 `DROP PACKAGE BODY "PKG_ORDER"`。修改失敗時，還原腳本改回目標原本的規格與 body。
- Oracle 的 sequence 只能新增，語句不寫 `START WITH`，所以從最小值開始；遞減的 sequence（`INCREMENT BY` 為負數）從最大值開始。還原腳本為 `DROP SEQUENCE "SEQ_ORDER"`。
- 存檔格式依資料庫的工具慣例：SQL Server 每條語句後加一行 `GO`；Oracle 的一般 DDL 以 `;` 結尾，PL/SQL（procedure、function、trigger、type、package）以單獨一行的 `/` 結尾。檔案為 UTF-8（含 BOM）。

#### 情境：SQL 預覽的顯示方式
- 前提：收集清單有 3 項，第 3 項是刪除的 view。
- 操作：按「SQL 預覽」，選擇顯示方式。
- 結果：
  - 「全部一起顯示」（預設）：顯示整份 SQL，上方列出收集清單的全部警告。說明文字為「依清單順序產生 3 段 SQL（<目標的來源名稱>）。」。
  - 「一個檔案一個」：左側依清單順序列出檔名，規則同「一個項目一個檔案」，例如 `001_Table_dbo.Customer_Column_Email.sql`；有警告的檔名前標示 ⚠（有紅色原因時為紅色），例如 `⚠ 003_View_dbo.vOld.sql`。預設選取第一個檔案；點選檔名後，右側顯示該檔案的內容，上方只列出該檔案的警告。

#### 情境：SQL 預覽含有需手動處理的項目
- 前提：收集清單有 5 項，其中 2 項需手動處理。
- 操作：按「SQL 預覽」，選擇顯示方式。
- 結果：說明文字為「依清單順序產生 5 段 SQL（<目標的來源名稱>），其中 2 段需手動處理。」。
  - 「全部一起顯示」：只有由工具執行的 3 項，上方提示「需手動處理的 2 個項目不列在這裡，請選「一個檔案一個」查看。」；5 項都需手動處理時，顯示「（沒有由工具執行的項目）」。
  - 「一個檔案一個」：檔名清單先列由工具執行的 3 個檔案，再於標題「需手動處理」之下列出 2 個檔案，各自從 `001` 編號。

#### 情境：產生 SQL 檔案
- 前提：收集清單有 3 項並已暫存。
- 操作：按「產生 SQL 檔案」，選資料庫類型與輸出方式，按「產生檔案」。
- 結果：
  - 「集中在同一個檔案」：寫出一個檔案，內容與 SQL 預覽相同；預設存檔位置為專案 YAML 資料夾的上一層的 `sql\update_<今天日期>.sql`，例如 `D:\Projects\ERP\sql\update_20261221.sql`（沒有選擇專案時為「文件」資料夾下的 `sql`）。
  - 「一個項目一個檔案」：在存放資料夾（預設 `sql\update_<今天日期>\`）寫出 3 個檔案，檔名為「順序_物件類型_物件_項目類型_項目」，例如 `001_Table_dbo.Customer_Column_Email.sql`、`002_Table_dbo.Customer_Index_IX_Name.sql`、`003_Table_dbo.OrderHistory.sql`。項目類型為 `Column`、`PrimaryKey`、`ForeignKey`、`Index`、`Constraint`；整個 table 與程式物件沒有項目類型，例如 `001_Sequence_SEQ_ORDER.sql`、`002_Package_PKG_ORDER.sql`。同一個欄位拆成兩項時，結尾加上屬性，例如 `003_Table_dbo.Customer_Column_Id_Description.sql`。
  - 結果面板顯示「產生 SQL 檔案 結果」「完成 3」與每個檔案的完整路徑；寫入失敗時顯示「無法寫入 SQL 檔案：<原因>」。

#### 情境：產生 SQL 檔案，含有需手動處理的項目
- 前提：收集清單有 5 項並已暫存，其中 `Order.IX_Date` 與 `Customer.Id` 的 IDENTITY 需手動處理。
- 操作：按「產生 SQL 檔案」，選任一種輸出方式，按「產生檔案」。
- 結果：由工具執行的 3 項依輸出方式寫出。需手動處理的 2 項一律一個項目一個檔案，寫到「需手動處理的存放資料夾」（預設 `sql\update_<今天日期>_manual\`），從 `001` 編號：`001_Table_dbo.Order_Index_IX_Date.sql`、`002_Table_dbo.Customer_Column_Id_IDENTITY.sql`。清單只有需手動處理的項目時，只寫出這個資料夾。

#### 情境：執行更新，含有需手動處理的項目
- 前提：收集清單有 5 項並已暫存，其中 2 項需手動處理。
- 操作：按「執行更新」，確認後按「執行」。
- 結果：視窗的說明加上「需手動處理的 2 個項目不會執行。」；只執行其他 3 項。結果面板的摘要加上「需手動處理 2」，最下方列出這 2 項「– 需手動處理」，可以各自按「複製 SQL」。清單只有需手動處理的項目時，「執行更新」不能按。

#### 情境：執行更新的確認
- 前提：收集清單已暫存。
- 操作：按「執行更新」。
- 結果：視窗固定顯示比對的目標連線（第一步手動輸入的連線顯示為「臨時連線 <Host>/<Database>」），不能改選其他連線。輸入的確認文字與連線名稱相同（臨時連線為 `<Host>/<Database>`）才能按「執行」；工具開啟後還沒輸入過該連線的密碼時，要先輸入密碼。連線名稱含 `production`（不分大小寫）時顯示「目標是正式環境（Production），請再次確認清單內容與順序。」。

#### 情境：目標不能執行更新
- 前提：收集清單已暫存，目標是 YAML 資料夾（例如基準是 DEV 資料庫、目標是專案 YAML）。
- 操作：進入第三步。
- 結果：「執行更新」停用，卡片說明「目標不是資料庫，無法執行更新」；要寫入目標時使用「套用到 YAML」或「Commit」。目標是還不支援執行的資料庫時，說明「目前不支援對 <資料庫> 執行更新」。

#### 情境：SQL Server 執行成功
- 前提：目標是 SQL Server 連線。
- 操作：確認後按「執行」。
- 結果：所有語句在同一個交易中依序執行，全部成功後 commit；結果面板標題為「執行更新結果（<連線>，交易模式）」，摘要「全部成功 N」，每條語句顯示「✓ 成功」、所屬的項目（例如 `Table dbo.Customer / 欄位 Email`）與語句的第一行。

#### 情境：SQL Server 執行失敗，交易仍可 commit
- 前提：清單第 2 條語句執行失敗，資料庫沒有把交易標成只能 Rollback（例如找不到語句中的 table）。
- 操作：確認後按「執行」。
- 結果：停在第 2 條，後面的語句不執行；顯示「執行已停在第 2 條。交易尚未 commit，前 1 條已成功的語句尚未生效。」與兩個按鈕：
  - 「Rollback 全部」：結果顯示「已 Rollback，資料庫維持執行前狀態」，已成功的語句顯示「↶ 已 Rollback」。
  - 「Commit 已成功的 1 條」：結果顯示「已 commit 1 條　失敗 1　未執行 N」。
- 失敗的那條下方顯示資料庫的錯誤訊息；未執行的語句顯示「– 未執行」。

#### 情境：SQL Server 執行失敗，資料庫已自動 Rollback
- 前提：失敗的語句讓 SQL Server 把交易標成只能 Rollback（大多數 DDL 錯誤都是，例如 `CREATE TABLE` 的名稱已存在、`ALTER COLUMN` 時資料會被截斷）。
- 操作：確認後按「執行」。
- 結果：摘要顯示「第 N 條失敗　資料庫已自動 Rollback，維持執行前狀態」，已成功的語句顯示「↶ 已 Rollback」，不顯示 Rollback／Commit 按鈕。

#### 情境：清單含不能在交易中執行的語句
- 前提：目標是 SQL Server，清單含全文檢索索引等不能在交易中執行的語句。
- 操作：按「執行更新」。
- 結果：第三步警告列出這些項目；執行視窗顯示「清單含有不能在交易中執行的項目：<項目>。請移出清單後再執行。」，確認欄位與「執行」停用。這些項目可以改用「產生 SQL 檔案」手動執行。

#### 情境：Oracle 執行
- 前提：目標是 Oracle 連線。
- 操作：按「執行更新」。
- 結果：視窗說明「此資料庫的 DDL 會自動 commit，無法以交易 Rollback。…」，並顯示「還原腳本預覽（執行失敗時使用）」：假設全部語句都執行成功時，依相反順序撤銷每條語句的還原語句。還原語句依執行前目標的結構產生（新增的 table、column 改回 DROP；修改的 column、constraint、index 改回目標原本的定義；修改的欄位描述改回目標原本的描述；程式物件改回目標原本的定義或 DROP）；DROP TABLE、DROP COLUMN 只用於撤銷本次新建的 table、column（[ADR 0002](../adr/0002-restore-script-for-non-transactional-ddl.md)）。結果面板標題為「執行更新結果（<連線>，還原腳本模式）」。

#### 情境：Oracle 執行失敗
- 前提：目標是 Oracle，第 3 條語句執行失敗。
- 操作：確認後按「執行」。
- 結果：停在第 3 條，顯示「執行已停在第 3 條。此資料庫的 DDL 會自動 commit，前 2 條已經生效。」、撤銷前 2 條的還原腳本，以及兩個按鈕：
  - 「執行還原腳本」：依相反順序執行還原語句，已成功的語句顯示「↶ 已還原」，下方逐條列出還原語句的結果；全部成功時摘要「已執行還原腳本，結構已回到執行前狀態」，有失敗時「還原腳本有 N 條失敗，請手動確認目標結構」。
  - 「保留已執行的 2 條」：摘要「已保留 2 條　失敗 1　未執行 N」。
- 程式物件編譯失敗也算失敗，錯誤訊息為「編譯錯誤：<Oracle 的錯誤內容>」；以 `CREATE OR REPLACE` 取代的物件即使編譯失敗也會被取代，所以還原腳本會一併還原它。

### 限制

- 執行失敗、還沒選擇 Rollback／Commit 或還原／保留之前，「產生 SQL 檔案」「執行更新」停用。
- 連線失敗或密碼錯誤時，結果面板顯示「無法執行」與錯誤訊息，下次開啟執行視窗時，密碼欄帶入上次使用的密碼，不顯示「✓ 已輸入」。

## 不包含

- 產生 PostgreSQL、MySQL/MariaDB 的 SQL，以及執行更新到這兩種資料庫。
