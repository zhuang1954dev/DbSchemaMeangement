# Schema 比對

- 涉及模組：Domain, Application, Infrastructure.Files, Infrastructure.Git, Infrastructure.SqlServer, Infrastructure.Oracle, App
- 原型：[compare.html](../prototype/compare.html) 第一、二步（`compare-source.js`、`compare-diff.js`）

## 規格

### 入口

- 首頁的「比對並更新」任務卡。

### 行為

- 比對分三步：選基準與目標 → 檢視差異並勾選 → 收集清單與執行。基準是要套用的結構，目標是被更新的一方；兩者可以按「⇄」對調。
- 頁面上方的步驟列顯示三個步驟：目前的步驟以橘色圓圈標示，到過但不是目前的步驟顯示 ✓，可以點選回到該步（例如在第三步點「選基準與目標」回到第一步，第二、三步仍顯示 ✓）。
- 第一步：基準與目標各選一個來源，先選「來源類型」，再選「選擇來源」：
  - 實際資料庫：專案設定的連線（下方顯示資料庫種類，例如「資料庫：SQL Server」），或「手動輸入...」（顯示資料庫類型、Server、Port、Database、Login 等連線欄位）。
  - YAML 資料夾：「目前專案 YAML」（下方顯示「位置：<路徑>」），或「指定其他資料夾...」（顯示路徑欄與「瀏覽…」）。
- 相同種類的資料庫之間，任意兩種來源可以兩兩比對；種類不同時（例如 SQL Server 對 Oracle），基準與目標都必須是 YAML 資料夾，有一邊是資料庫時不連線，直接在第一步顯示「資料庫種類不同（SqlServer 對 Oracle）時，基準與目標都必須是 YAML 資料夾」。比對前不需要 commit；基準與目標不能是同一個來源。
- 沒有選擇專案時也可以比對，「選擇來源」只有「手動輸入...」與「指定其他資料夾...」；手動輸入的連線不會存進任何專案，關閉工具後就清除。
- 來源是資料庫時，該側的欄位下方顯示密碼欄；還沒輸入過密碼時不能開始比對。輸入並比對成功後，該側顯示「✓ 密碼已輸入」與「重新輸入」，工具開著期間記住，不存檔。
- 資料庫連線失敗時，在第一步顯示錯誤訊息並且不進入第二步；錯誤的密碼不會被記住，密碼欄保留剛才使用的密碼。
- 相同種類的資料庫之間依 `dbType`（原始型別）比對；種類不同時依 `type`（通用型別）比對，物件名稱以不含 schema 前綴、不分大小寫的名稱配對（例如 `dbo.Customer` 對 `public.customer`）。例如 SQL Server 的 `nvarchar(200)` 與 PostgreSQL 的 `varchar(200)` 視為相同。
- 欄位描述也列入比對，跨資料庫種類也比對，區分大小寫；只有描述不同的欄位列為「修改」，可以勾選。
- 以下設定也列入比對，差異說明例如 `IDENTITY：無 → (1,1)`、`ON DELETE：無 → CASCADE`：
  - column：IDENTITY 的起始值與增量（Oracle 之間只比對增量與產生方式 `ALWAYS`、`BY DEFAULT`，例如 `(1,1)` 與 `(171,1)` 不列為差異）、computed column（Oracle 為 virtual column）的運算式與 PERSISTED。
  - index：使用 DESC 的欄位、CLUSTERED、INCLUDE 欄位（包含順序）、篩選條件；primary key：NONCLUSTERED；foreign key：`ON DELETE`、`ON UPDATE`。
  - 跨資料庫種類時，不比對只有 SQL Server 才有的設定：PERSISTED、CLUSTERED、NONCLUSTERED、INCLUDE 欄位、篩選條件、`ON UPDATE`。
- view、stored procedure、function、package、trigger、type 比對定義的文字差異（換行格式與結尾空白不算差異），跨 DB 也照樣比對。
- 目標是 SQL Server、Oracle 連線時，比對時一併讀取哪些物件使用 Type，以及 Type（SQL Server 加上這些物件）的授權，用來判斷是否需手動處理與產生 SQL；不存進 YAML，也不列為差異。例如兩邊的 `dbo.Phone` 授權對象不同時，不列出差異。
- sequence 只比對是否存在：兩邊都有同名的 sequence 時不列出，不論目前號碼與設定（例如 `INCREMENT BY`）是否相同。
- 物件類型依使用關係排列：Sequence → Type → Table → View → Procedure → Function → Package → Trigger；差異樹、物件類型篩選與「全選」加入收集清單的順序都相同。例如同時新增 `SEQ_ORDER` 與使用它的 `TRG_ORDER`，按「全選」後 `SEQ_ORDER` 排在前面。
- 第二步的畫面分成三塊：上方一行工具列（新增、刪除、修改、需手動處理、不支援／無法轉換的數量，方向說明「ⓘ」，搜尋，差異類型與物件類型篩選，「全選」「取消」「展開」「收合」）、左側差異樹、右側選取項目的明細；不顯示頁面標題與說明文字，只保留步驟列。方向說明收在數量右側的「ⓘ」，滑鼠移上去分三行顯示，每行是顏色標籤加說明（「新增」只有基準有、「刪除」只有目標有、「修改」兩邊都有，內容不同）；工具列空間不足時搜尋框縮小。統計數字一律依完整的比對結果計算，不受篩選影響。
- 差異樹依「物件類型 → 物件 → 分類 → 子項」分層。分類有 Columns、Keys（Primary Key、Foreign Key）、Indexes、Constraints（Check、Default、Unique，名稱後註明種類）。進入第二步時全部收合，只看得到物件類型；「展開」展開到物件（列出每個物件，物件底下的分類與子項不展開）；「收合」全部收合到物件類型。物件展開時，底下的分類預設展開。
- table 整個新增或刪除、程式物件（view、stored procedure、function、package、trigger、type、sequence）只有一個差異項目，物件那一列本身就是項目，不能展開。
- 物件名稱不顯示 schema，例如 `dbo.PARAMETER_DAT` 顯示為 `PARAMETER_DAT`；比對、配對與搜尋仍使用完整名稱。
- 每個節點顯示勾選框、名稱、差異數（可展開的節點）、差異類型標籤（新增、刪除、修改）與一句差異說明。差異說明的內容：
  - 修改的子項寫出不同的屬性，由目標的值變成基準的值，例如 `Length：100 → 200；Nullable：NULL → NOT NULL`、`描述：信箱 → 客戶電子郵件`；描述有多行時接成一行。
  - 新增、刪除的子項寫出存在那一邊的摘要，例如 `nvarchar(200) NULL`。
  - 整個新增或刪除的 table 寫出欄位數，例如「整個 table（3 個欄位）」。
  - 程式物件寫出行數，例如「定義：3 行不同」。
- 樹的上方寫明方向：新增＝基準有、目標沒有；刪除＝目標有、基準沒有；修改＝兩邊不同。
- 每一層都可以整組勾選，只勾了部分時顯示半選；按半選的核取方塊會全部勾選。
- 整列都可以點：按物件或子項那一列的任何位置（勾選框、▸ 除外），右側顯示明細，選取的那一列上底色；按物件類型或分類那一列的任何位置（勾選框除外）展開或收合。
  - 子項：「屬性｜基準｜目標」表，相同的屬性也列出，不同的屬性整列上黃底。只存在一邊時，另一邊每一列寫「（不存在）」，整列以綠底（只有基準有）或紅底（只有目標有）標示。各子項的屬性：Column 為 dbType、type、Length、Precision、Scale、Unicode、Nullable、描述（沒有描述時顯示 `—`）、IDENTITY、運算式、PERSISTED；Index 為 Columns（使用 DESC 的欄位寫成 `OrderDate DESC`）、Unique、CLUSTERED、INCLUDE、篩選條件；Primary Key 為 Columns、NONCLUSTERED；Foreign Key 為 Columns、參照 table、參照欄位、ON DELETE、ON UPDATE；IDENTITY 等設定兩邊都沒有使用時不列出；只有一邊使用時，另一邊寫「無」。Constraint 為種類、Columns、運算式。跨 DB 時 dbType 不同不算差異（`type` 為 `other` 時除外）。
  - 整個新增或刪除的 table：列出存在那一邊的所有欄位（有描述時寫在型別後面，例如 `nvarchar(200) NULL，描述：客戶電子郵件`），另一邊寫「（不存在）」，下方列出 Primary Key、Index、Foreign Key、Constraint 的摘要。
  - 修改的 table：列出底下每一項差異的「類型｜名稱｜差異｜說明」摘要表。
  - 程式物件：左右兩窗（基準、目標）顯示兩邊的完整定義，附行號，以背景色標出不同的行與字元，沒有該側的行以灰底標示，不折行。兩窗各有直向與橫向捲軸，捲動任一邊時另一邊同步捲到相同位置，對應的行停在同一個高度。例如在基準窗往下捲到第 30 行、往右捲 300px，目標窗也顯示第 30 行附近、同樣往右 300px。
  - 表格的文字一律不換行；內容超過明細區塊的寬度時，可以左右捲動，捲軸固定在明細區塊的下緣與右緣，不用先捲到內容最下方。
  - 明細上方寫出差異類型代表的操作，例如「新增：基準有、目標沒有，勾選後會新增到目標。」；不能勾選的項目改寫原因。
- 明細標題列右側有「在新視窗開啟」：按下後開啟明細視窗（預設 900×600，可調整大小、拖到其他螢幕），開著時仍可操作主視窗。明細視窗跟著左側的選取更新，例如先選 `PARAM_VALUE` 再改選 `V_PARAMETER`，視窗改顯示 `V_PARAMETER` 的定義；只會有一個明細視窗，已開啟時再按會把它帶到最前面。離開第二步或離開比對頁時，明細視窗自動關閉。
- 搜尋（比對物件名稱、子項、差異說明與兩邊內容）、差異類型篩選、物件類型篩選同時生效；「全選」「取消」只作用在目前顯示的項目。
- 勾選的項目依勾選順序加入收集清單；取消後再勾選會排到最後。畫面右下角顯示已收集的項目數與「下一步：收集清單與執行 →」，沒有收集任何項目時不能按。收集清單見 [collection.md](collection.md)。

#### 情境：不能勾選的項目
- 前提：差異清單中有下列項目：目標有、基準沒有的 table 或 column；跨 DB 時 `type` 為 `other` 的 column。
- 操作：勾選該項目，或對它所在的群組按「全選」。
- 結果：該項目不能勾選、不會被全選；名稱後顯示「不支援 DROP」（刪除 table、刪除 column）或「無法轉換」（`type` 為 `other`）標籤，滑鼠移上去顯示原因。

#### 情境：需手動處理的項目
- 「需手動處理」指無法在「執行更新」中使用的項目。相同種類的資料庫之間，目標缺少、要新建立的項目都由工具執行，例如 Oracle 新增 IDENTITY 欄位、新增 `CREATE INDEX … ("D" DESC)`。
- 前提：目標是資料庫，或跨資料庫種類；差異清單中有下列任一種項目：
  - 已存在的 column：IDENTITY 不同；運算式不同；一般欄位與 computed column（virtual column）互換。
  - 修改的 index 使用 DESC 或 CLUSTERED、primary key 使用 NONCLUSTERED、foreign key 使用 `ON UPDATE`；任一邊使用都算。
  - index 只有 INCLUDE 欄位的順序不同，例如 `(OrderDate, Amount)` 與 `(Amount, OrderDate)`。
  - SQL Server 修改的 Type，有工具不能重建的物件使用它：
    - table 的欄位使用這個 Type，例如 `dbo.Customer.Mobile` 的型別是 `dbo.Phone`。
    - function 使用這個 Type，而 computed column 又使用該 function。
    - 加密、CLR、natively compiled 的程式物件，或有 index、trigger 的 view 使用這個 Type。
  - Oracle 修改的 Type，有 table（包含 materialized view）或其他 Type 使用它，例如 `ORDERS.ADDR` 的型別是 `T_ADDRESS`，或 `T_ADDRESS_LIST` 是 `TABLE OF T_ADDRESS`。只有 procedure、function、package、trigger、view 使用時不標示。其他使用者的 table 使用時讀取不到，不會標示，執行更新時會在 `DROP TYPE` 失敗，Type 維持原狀。
  - 跨資料庫種類新增的 table 或 column 含有 IDENTITY、computed column，使用 DESC、CLUSTERED、NONCLUSTERED、`ON UPDATE`，或不能換算的設定（例如篩選條件、INCLUDE 欄位）；新增的 index、primary key、foreign key 使用這些設定時也一樣。
- 操作：檢視並勾選該項目。
- 結果：名稱後顯示「需手動處理」標籤，可以勾選；明細上方寫出原因，例如「需手動處理：IDENTITY 不同，要在 SSMS 重建 table。工具不會執行，勾選後可在第三步取得 SQL 或操作步驟。」，不顯示 SQL。
- 修改的項目只有下列差異時由工具執行，不顯示標籤：computed column 的描述或 PERSISTED、index 的篩選條件、INCLUDE 的欄位不同、foreign key 的 `ON DELETE`，以及刪除 index、key。

#### 情境：目標多出來的 sequence
- 前提：目標有 `SEQ_OLD`，基準沒有。
- 操作：檢視該項目。
- 結果：列為「刪除」，不能勾選。
  - 目標是資料庫：標示「不支援 DROP」。
  - 目標是 YAML，且與基準種類相同：標示「需手動處理」，明細說明「需手動處理：工具不會刪除 sequence，請自行刪除 sequences/SEQ_OLD.yaml。」。

#### 情境：同一個欄位只有一部分需手動處理
- 前提：目標是資料庫，`Customer.Id` 的描述與 IDENTITY 都不同。
- 操作：檢視並勾選 `Id`。
- 結果：差異清單只有一列 `Id`，標示「部分需手動處理」；勾選後，描述（由工具執行）與 IDENTITY（需手動處理）兩項一起加入收集清單。在第三步只移出其中一項時，`Id` 顯示為部分勾選。
- IDENTITY 與型別都不同，而且欄位被 primary key、foreign key、index 或 constraint 使用時，不拆成兩項，整個欄位標示「需手動處理」；要從 IDENTITY 改成可以是 NULL 的一般欄位時也一樣，因為 IDENTITY 欄位不能是 NULL。
- SQL Server 的欄位要刪除並重建時（例如運算式不同），描述會一起消失，也不拆成兩項。

#### 情境：目標是 YAML 資料夾
- 前提：基準與目標的資料庫種類相同，目標是 YAML 資料夾。
- 操作：檢視上述項目。
- 結果：不標示「需手動處理」，可以勾選並套用到 YAML。

#### 情境：目標是空的 YAML 資料夾
- 前提：目標是沒有 schema 的 YAML 資料夾（不存在、沒有 `database.yaml`，或沒有任何物件）。
- 操作：開始比對。
- 結果：所有物件皆為新增，第二步上方顯示「目標 YAML 資料夾為空，所有物件皆為新增」的提示與「全選」按鈕。

### 限制

- 目前只能讀取 SQL Server 與 Oracle 的資料庫；MySQL/MariaDB、PostgreSQL 選為來源時顯示「尚未支援讀取這種資料庫的 schema」。
- Oracle 讀取連線使用者自己的 schema，物件名稱不含 owner。
