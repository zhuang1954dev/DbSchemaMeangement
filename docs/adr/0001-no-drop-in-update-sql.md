# 0001 更新 SQL 不產生 DROP TABLE、TRUNCATE TABLE、DROP COLUMN

- 狀態：已採用
- 日期：2026-12-18
- 相關：#3

## 背景

使用者要求 table 不支援 DROP、TRUNCATE，之後補充 DROP COLUMN 也禁止；同時要求 sp、view、function、table 執行更新失敗時都要能還原。MySQL/MariaDB、Oracle 的還原腳本要撤銷「本次新建的 table 或 column」時，只能用 DROP TABLE 或 DROP COLUMN，跟禁止規則衝突。禁止這三種語法的理由：未記錄。

## 選項

- 還原腳本可以用 DROP TABLE、DROP COLUMN，但只限本次執行中新建的 table 和 column：新增的 table 和 column 都能還原。
- 還原腳本也不能用：MySQL/MariaDB、Oracle 上的新增 table 和 column 不能「執行更新」，只能產生 SQL 檔案手動執行。

## 決定

更新 SQL 不產生 DROP TABLE、TRUNCATE TABLE、DROP COLUMN；目標有、基準沒有的 table 和 column 差異不能勾選。還原腳本例外，可以用 DROP TABLE、DROP COLUMN，但只限本次執行中新建的 table 和 column。理由：使用者要求 table 都要能還原。

## 後果

- 要刪除 table 或 column 時，使用者必須自行處理。
- SQL 產生器必須保證更新 SQL 不輸出這三種語法；還原腳本要能判斷哪些 table 和 column 是本次新建的。
