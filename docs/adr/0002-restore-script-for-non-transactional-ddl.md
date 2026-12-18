# 0002 MySQL/MariaDB、Oracle 以還原腳本代替交易 Rollback

- 狀態：已採用
- 日期：2026-12-18
- 相關：#3

## 背景

使用者要求執行更新失敗時可以 Rollback、一律在交易中執行，而且 sp、view、function、table 都要能還原。MySQL/MariaDB、Oracle 的 DDL 會自動 commit，用交易無法 Rollback DDL。

## 選項

- 交易可以由使用者選擇開或關：使用者可能關掉交易，跟「失敗要能 Rollback」衝突，已否決。
- MySQL/MariaDB、Oracle 失敗時直接停止、不復原：已執行的 DDL 留在資料庫裡，不符合「都要能還原」。
- SQL Server、PostgreSQL 一律用交易；MySQL/MariaDB、Oracle 在執行前備份受影響物件的定義並產生還原腳本。

## 決定

採用第三個選項。SQL Server、PostgreSQL 一律在同一個交易中執行，失敗時可以 Rollback 全部，或 Commit 已成功的語句。MySQL/MariaDB、Oracle 在執行前備份受影響物件的現有定義並產生還原腳本，失敗時可以依相反順序執行還原腳本，或選擇保留。

## 後果

- 還原腳本只還原結構。
- 不能在交易中執行的語句（例如 SQL Server 的全文檢索索引），在 SQL Server 和 PostgreSQL 上不能「執行更新」，必須改用產生 SQL 檔案。
