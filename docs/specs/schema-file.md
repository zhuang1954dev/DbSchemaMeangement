# Schema 檔案（YAML 資料夾）

- 涉及模組：Infrastructure.Files
- 原型：無（沒有畫面）

## 規格

### 行為

- 一個 schema 一個資料夾；`database.yaml` 記錄資料庫種類（`dbKind`），每個物件一個 YAML 檔，放在 `tables/`、`views/`、`procedures/`、`functions/`、`triggers/`、`types/`。例如 `dbo.Customer` 存成 `tables/dbo.Customer.yaml`。
- 沒有物件的類型不建立資料夾；MySQL/MariaDB 沒有 type，不會有 `types/`。
- 只存結構，不存資料與連線資訊（主機、帳號、密碼）。
- 檔名以物件名稱命名；名稱含檔名不能用的字元與 `%` 時，該字元寫成 `%` 加兩位十六進位（例如 `a/b` 存成 `a%2Fb.yaml`）。
- 同一類型中名稱只差大小寫的物件，依字元順序（大寫在前）從第二個起在檔名後面加 `%2`、`%3`，例如 `ORDERS` 存成 `ORDERS.yaml`、`Orders` 存成 `Orders%2.yaml`（[ADR 0008](../adr/0008-numbered-file-names-for-case-only-differences.md)）。
- column 存 `dbType`（讀到的原始型別）與 `type`（通用型別，依對照表換算）；`length` 只用於字串與二進位型別，`precision`、`scale` 只用於數值型別，不存小數秒精度；字串型別另存 `unicode`。
- column 的描述存成 `description`，例如 `description: 客戶電子郵件`；沒有描述時不寫這一行。描述讀自 SQL Server 的 extended property `MS_Description`、Oracle 的欄位 comment。
- 對照表沒有的型別，`type` 記成 `other`。
- table 檔包含 columns、primaryKey、indexes、foreignKeys、constraints（`kind` 為 `check`、`default`、`unique`）。
- view、stored procedure、function、trigger、type 的檔案只有 `name` 與 `definition`；`definition` 保存原始定義語法，多行時以 `|` 區塊原樣保存。

#### 情境：存檔時 schema 已沒有的物件
- 前提：資料夾內已有 `tables/dbo.Customer.yaml`。
- 操作：以不含 `dbo.Customer` 的 schema 存檔。
- 結果：`tables/dbo.Customer.yaml` 被刪除；該類型已沒有任何物件時，資料夾一併移除。

#### 情境：物件名稱只改大小寫
- 前提：資料夾內已有 `tables/Orders.yaml`。
- 操作：以名稱改為 `ORDERS` 的 schema 存檔。
- 結果：`tables/Orders.yaml` 被刪除，建立 `tables/ORDERS.yaml`。

#### 情境：讀取沒有 database.yaml 的資料夾
- 前提：資料夾不存在或是空的。
- 操作：讀取該資料夾。
- 結果：視為沒有 schema（所有物件都會是比對時的「新增」）。

### 通用型別對照

| `type` | SQL Server | MySQL/MariaDB | PostgreSQL | Oracle |
|---|---|---|---|---|
| `smallInt` | tinyint、smallint | tinyint、smallint、year | smallint | NUMBER(p≤4, 0) |
| `int` | int | mediumint、int | integer | NUMBER(5≤p≤9, 0) |
| `bigInt` | bigint | bigint | bigint | NUMBER(10≤p≤18, 0) |
| `decimal` | decimal、numeric、money、smallmoney | decimal、numeric | numeric、money | NUMBER（其餘） |
| `float` | real | float | real | BINARY_FLOAT |
| `double` | float | double | double precision | FLOAT、BINARY_DOUBLE |
| `boolean` | bit | bit、bool、boolean | boolean | — |
| `string` | char、varchar、nchar、nvarchar | char、varchar | character、character varying | CHAR、VARCHAR2、NCHAR、NVARCHAR2 |
| `text` | text、ntext、varchar(max)、nvarchar(max) | tinytext～longtext | text | CLOB、NCLOB、LONG |
| `date` | date | date | date | — |
| `time` | time | time | time | — |
| `dateTime` | smalldatetime、datetime、datetime2 | datetime、timestamp | timestamp | DATE、TIMESTAMP |
| `dateTimeOffset` | datetimeoffset | — | timestamptz | TIMESTAMP WITH (LOCAL) TIME ZONE |
| `binary` | binary、varbinary、image | binary、varbinary、blob 系列 | bytea | RAW、LONG RAW、BLOB |
| `guid` | uniqueidentifier | — | uuid | — |
| `json` | — | json | json、jsonb | — |
| `xml` | xml | — | xml | XMLTYPE |

- `unicode`：SQL Server 的 nchar、nvarchar、ntext 與 Oracle 的 NCHAR、NVARCHAR2、NCLOB 為 `true`，char、varchar、text 與 Oracle 的 CHAR、VARCHAR2、CLOB 為 `false`；MySQL/MariaDB、PostgreSQL 沒有獨立的 Unicode 字串型別，一律 `true`。
