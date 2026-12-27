# 0009 修改 Type 時刪除重建，並一併重建使用它的物件

- 狀態：已採用
- 日期：2026-12-27
- 相關：#134

## 背景

SQL Server 沒有修改 Type 的語法，有 procedure、function 等物件使用時也不能刪除（錯誤 3732），所以原本產生的 `DROP TYPE` 在這種情況會執行失敗。Oracle 以 `CREATE OR REPLACE` 修改 Type 時，基準沒有 body、目標有 body 的話，舊的 body 會留在目標，每次比對都會再出現相同的差異。使用者要求 Type 一律刪除重建。

## 選項

- 全部標示「需手動處理」：使用者要自己處理工具做得到的事，已否決。
- 使用 `DROP TYPE … FORCE`：只有 Oracle 可以使用；實測 table 使用該 Type 的欄位會消失，已否決。
- 刪除重建，並一併重建使用它的物件。

## 決定

採用第三個選項，不使用 `FORCE`。

- SQL Server：在同一個交易中，先刪除使用 Type 的 procedure、function、view、table type 與 constraint，再刪除並重建 Type，最後依相反順序重建這些物件並加回授權。
- Oracle：刪除重建 Type 並加回授權；procedure 等程式物件不會擋住刪除，不需要重建。
- 有工具不能重建的物件使用 Type 時，標示「需手動處理」（ADR 0008），例如 table 的欄位、computed column，以及 Oracle 的其他 Type。

理由：使用者要求能自動處理的就自動處理。

## 後果

- 工具會重建使用者沒有勾選的物件，所以要在警告中列出。
- 刪除物件時授權會消失，所以比對時要從目標資料庫讀取使用情況與授權；這些資訊不存進 YAML。
- 以 YAML 為目標比對時沒有這些資訊，只能顯示警告；有物件使用時執行會失敗。
