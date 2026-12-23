# 0007 欄位描述納入 schema 與更新 SQL

- 狀態：已採用
- 日期：2026-12-23
- 相關：#<需求 issue 編號，建立後填入>

## 背景

使用者要求增加欄位描述的比對與顯示。目前 schema 模型與 YAML 都沒有欄位描述，讀取資料庫時也不會讀出描述。

## 選項

- 描述的差異可勾選並更新到目標：可以產生 SQL、執行更新、套用到 YAML 與 Commit，和長度、型別差異的操作一致。
- 只顯示差異：不能勾選，也不產生 SQL。

## 決定

採用第一個選項。欄位描述是 column 的屬性，存進 table 的 YAML 檔（`description`），例如 `tables/dbo.Customer.yaml` 的 `Email` 欄位記錄 `description: 客戶電子郵件`。描述不同就算欄位有差異，更新 SQL 會寫入描述：

- SQL Server：寫入欄位的 extended property `MS_Description`。
- Oracle：`COMMENT ON COLUMN`。

選擇這個選項的理由：未記錄。

## 後果

- SQL Server 寫入 extended property 時必須指定 schema，所以用 `SCHEMA_NAME()` 取得連線帳號的預設 schema，不寫出固定的 schema 名稱，維持 [ADR 0006](0006-sql-without-schema.md)。
- Oracle 的 `COMMENT ON COLUMN` 會自動 commit，還原腳本要把描述改回執行前的內容（[ADR 0002](0002-restore-script-for-non-transactional-ddl.md)）。
- 之後支援 MySQL/MariaDB、PostgreSQL 時，也要讀取並產生欄位描述。
