# Git Commit

- 涉及模組：Infrastructure.Git
- 原型：[compare.html](../prototype/compare.html) 第三步的 Commit（`collection-actions.js`）、[git-settings.html](../prototype/git-settings.html)

## 規格

### 行為

- 工具呼叫電腦上的 `git` 指令；電腦沒有安裝 git 時，操作失敗並顯示「無法執行 git，請確認電腦已安裝 git」。
- 工具不提供 pull、push、merge；衝突由使用者用自己的 git 工具處理。

#### 情境：Commit
- 前提：專案的 YAML 資料夾在 git repo 內。
- 操作：從收集清單執行 Commit。
- 結果：收集項目套用到 YAML 資料夾，並 commit 資料夾內新增、修改、刪除的檔案；資料夾外的檔案（包含已暫存的）不會進入這個 commit。commit 的作者沿用電腦上的 git 設定。

#### 情境：沒有異動
- 前提：YAML 資料夾內的檔案與最後一次 commit 相同。
- 操作：Commit。
- 結果：不建立 commit。

#### 情境：YAML 資料夾不在 git repo 內
- 前提：YAML 資料夾不在任何 git repo 內。
- 操作：Commit。
- 結果：顯示「資料夾不在 git repo 內」，不建立 commit，也不會執行 `git init`。

## 不包含

- pull、push、merge、branch 操作。
