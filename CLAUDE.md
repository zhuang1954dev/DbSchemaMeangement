# DbSchemaManager

repo：DbSchemaMeangement

## 專案目標

管理與比對 SQL Server、MySQL/MariaDB、PostgreSQL、Oracle 的 schema。schema 存成 YAML，可選用 git 保存異動紀錄；在 GUI 顯示差異並由使用者選擇項目，產生 SQL 存檔或直接執行到目標 DB。

## 技術選型

- C#、.NET 10
- GUI：Avalonia（MVVM）
- 測試：xUnit
- 決策理由見 [ADR 0003](docs/adr/0003-dotnet-avalonia-clean-architecture.md)

## 目錄結構

- `src/DbSchemaManager.Domain`：schema 模型與比對邏輯
- `src/DbSchemaManager.Application`：use case 與介面定義
- `src/DbSchemaManager.Infrastructure.SqlServer`、`.MySql`、`.PostgreSql`、`.Oracle`：各資料庫的 schema 讀取、SQL 產生、SQL 執行
- `src/DbSchemaManager.Infrastructure.Files`：YAML 讀寫
- `src/DbSchemaManager.Infrastructure.Git`：git 版本與異動紀錄讀取
- `src/DbSchemaManager.Desktop`：Avalonia GUI，負責組裝所有元件
- `tests/`：Domain、Application、Infrastructure、Desktop 各一個 xUnit 測試專案

## 開發規範

- 依賴方向：App、Infrastructure → Application → Domain；Domain 不引用外部套件。
- 每個資料庫的 Infrastructure 專案只引用該資料庫的 driver。例如 `Infrastructure.PostgreSql` 只引用 PostgreSQL 的 driver，不引用 SQL Server 的 driver。（[ADR 0003](docs/adr/0003-dotnet-avalonia-clean-architecture.md)）
- schema YAML 不得寫入連線資訊（主機、帳號、密碼）。
- 第一版發布前，不處理、也不詢問舊資料與相容性問題。

## Issue 設定

- scope label：`scope:domain`、`scope:application`、`scope:infrastructure`、`scope:app`、`scope:docs`

任務以 GitHub Issues 管理，規則見 [.claude/rules/issue-workflow.md](.claude/rules/issue-workflow.md)

## 回覆格式

- 回覆中提到 GitHub issue 或 PR 時，一律寫成可以點選的連結，包含表格與清單內的編號：
  - issue：`[#106](https://github.com/zhuang1954dev/DbSchemaMeangement/issues/106)`
  - PR：`[PR #116](https://github.com/zhuang1954dev/DbSchemaMeangement/pull/116)`
- commit message、issue 與 PR 內文維持 `#106`，GitHub 會自動轉成連結。

## req 設定

- 模組規範：啟用

## 專案專屬（不同步）

以下內容只在本專案有效，不同步到 `claude-config`。

### ADR 觸發條件

- 資料格式變更：`src/DbSchemaManager.Domain` 的 schema 模型型別、YAML 資料夾的檔案結構或欄位、匯出檔格式或加密方式、使用者電腦設定檔（專案清單、連線設定、暫存清單）的格式
- SQL 產生與執行規則變更：禁止的語句、交易處理、還原腳本
- `src/` 或 `tests/` 底下新增或移除專案

### UI 驗收條件

- 原型索引：[gui.html](docs/prototype/gui.html)，頁面與原型的對應以此為準
