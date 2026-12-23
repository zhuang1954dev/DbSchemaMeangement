# Git Commit

- 涉及模組：Infrastructure.Git
- 原型：[compare.html](../prototype/compare.html) 第三步的 Commit（`collection-actions.js`）、[git-settings.html](../prototype/git-settings.html)

## 規格

### 行為

- 工具呼叫電腦上的 `git` 指令；電腦沒有安裝 git 時，操作失敗並顯示「無法執行 git，請確認電腦已安裝 git」。
- 工具不提供 pull、push、merge；衝突由使用者用自己的 git 工具處理。
- 比對第三步按「Commit」開啟視窗：「Repository」顯示「<repo 根目錄>（YAML：<專案 YAML 相對路徑>）」，列出會異動的檔案與狀態（規則同「套用到 YAML」，見 [collection.md](collection.md)），「Commit Message」預設為「依比對結果更新 schema（<基準>）」，例如「依比對結果更新 schema（ERP Development）」，可以修改；輸入框可以輸入多行，按 Enter 換行、不會送出；預設高度 3 行，隨輸入內容增高，視窗到達螢幕高度後改在框內捲動；留白時不能按「套用並 Commit」。
- Commit 一律套用到專案 YAML，不能選其他資料夾。
- 結果面板標題為「Commit 結果」，顯示「完成 N」、「commit <hash 前 7 碼>」與每個檔案。
- 沒有選擇專案時，Commit 卡片停用，說明改成「沒有選擇專案，不能 Commit」。

#### 情境：Commit
- 前提：專案的 YAML 資料夾在 git repo 內。
- 操作：從收集清單執行 Commit。
- 結果：收集項目套用到 YAML 資料夾，並 commit 資料夾內新增、修改、刪除的檔案；資料夾外的檔案（包含已暫存的）不會進入這個 commit。commit 的作者沿用電腦上的 git 設定。

#### 情境：沒有異動
- 前提：YAML 資料夾內的檔案與最後一次 commit 相同。
- 操作：Commit。
- 結果：不建立 commit，結果面板顯示「沒有異動，未建立 commit」。

#### 情境：先套用到 YAML 再 Commit
- 前提：已用「套用到 YAML」寫入專案 YAML，還沒 commit。
- 操作：按「Commit」。
- 結果：視窗沒有列出檔案，顯示「清單中的物件與專案 YAML 的內容相同，不會寫入檔案；資料夾內尚未 commit 的異動仍會 commit」；按「套用並 Commit」後 commit 先前寫入的檔案。

#### 情境：YAML 資料夾不在 git repo 內
- 前提：專案的 YAML 資料夾不在任何 git repo 內。
- 操作：看第三步的 Commit 卡片。
- 結果：卡片停用，說明改成「專案 YAML 資料夾不在 git repo 內，不能 Commit」；比對時不會執行 `git init`，要建立 repo 時到專案設定按「git init 並 commit」。

## 不包含

- pull、push、merge、branch 操作。
