# 0006 產生的 SQL 不加 schema

- 狀態：已採用
- 日期：2026-12-21
- 相關：#47

## 背景

使用者要求產生的 SQL 不加 schema，SQL 預覽、SQL 檔案、執行更新都適用，SQL Server、Oracle 都改，例如 `CREATE TABLE [dbo].[Customer_x]` 改成 `CREATE TABLE [Customer_x]`。不加 schema 的理由：未記錄。

## 選項

未記錄。

## 決定

產生的 SQL 中，物件名稱不加 schema；view、stored procedure、function 等程式物件的定義照原樣輸出，不移除定義內文字裡的 schema。畫面上的名稱與 YAML 保留 schema（例如 `dbo.Customer`、`tables/dbo.Customer.yaml`）。

## 後果

- SQL 執行在連線帳號的預設 schema；預設 schema 與 YAML 記錄的 schema 不同時，物件會建立或修改在預設 schema。
- 同一個 YAML 資料夾內，不同 schema 有同名物件時（例如 `dbo.Customer` 與 `sales.Customer`），產生的 SQL 無法區分兩者。
