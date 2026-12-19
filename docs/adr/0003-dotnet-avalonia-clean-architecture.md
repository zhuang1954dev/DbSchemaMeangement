# 0003 採用 .NET 10、Avalonia 與 Clean Architecture 分層

- 狀態：已採用
- 日期：2026-12-17
- 相關：#2

## 背景

要開發一個管理與比對 DB schema 的 GUI 工具，支援 SQL Server、MySQL/MariaDB、PostgreSQL、Oracle（#2）。repo 的 .gitignore 是 Visual Studio 範本。

## 選項

- GUI 框架：C# WinForms、C# WPF、ASP.NET Web、Avalonia。比較 WinForms 與 Avalonia 的差異後選擇 Avalonia；各選項的優缺點：未記錄。
- 架構：依全域規範「適合分層的專案採用 Clean Architecture」；其他架構選項：未記錄。
- Infrastructure 切分：依資料庫各拆一個專案，或合成一個專案（#2）。

## 決定

- 語言與執行環境：C#、.NET 10。
- GUI：Avalonia（MVVM）。選擇理由：未記錄。
- 分層：Domain、Application、Infrastructure、App 四層，依賴方向為 App、Infrastructure → Application → Domain。
- Infrastructure 依資料庫拆成 SqlServer、MySql、PostgreSql、Oracle 四個專案，另有 Files、Git 兩個專案；理由是每個專案只引用一個 driver，調整某一種資料庫時不影響其他資料庫（#2）。

## 後果

- Domain 不引用外部套件，比對與 SQL 產生邏輯可以不連資料庫單獨測試。
- 新增資料庫種類時，要新增一個 Infrastructure 專案。
