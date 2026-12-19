# 0005 以電腦上的 git 指令執行 commit 與讀取歷史

- 狀態：已採用
- 日期：2026-12-19
- 相關：#3、#15、#16

## 背景

YAML 資料夾可選用 git 保存異動紀錄。工具只需要「commit 資料夾內的檔案」與「讀取資料夾的 commit 紀錄與指定版本的內容」，不提供 pull、push、merge（#15、#16）。

## 選項

- 呼叫電腦上的 `git` 指令：不新增套件、不附帶原生函式庫；使用者電腦需要已安裝 git。
- `LibGit2Sharp`：不需要安裝 git；要新增套件與原生函式庫。

## 決定

採用第一個選項。`Infrastructure.Git` 以行程呼叫 `git`；找不到 git 時回報 `GitCommandException`（訊息提示確認已安裝 git）。

## 後果

- commit 的作者、email 與簽章設定沿用使用者電腦的 git 設定。
- `Infrastructure.Git` 沒有新增 `PackageReference`。
