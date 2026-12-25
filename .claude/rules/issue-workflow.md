# Issue 工作流程

任務與 bug 一律以 GitHub Issues 管理（repo 為目前目錄的 git remote）。專案專屬設定（scope label 等）見專案 `CLAUDE.md` 的 `## Issue 設定`。`/req`、`/bugfix` 與手動開發都依此規則。

## 1. Issue 類型與內文

| 類型 | 用途 | label |
|---|---|---|
| 需求 issue | 一個需求，作為 parent | `enhancement`＋`scope:*` |
| task issue | 需求拆出的一件事，以 sub-issue 掛在需求 issue 下 | `enhancement` 或 `documentation`＋`scope:*` |
| bug issue | 一個 bug，格式見 `/bugfix` | `bug`＋`scope:*` |
| 討論 issue | 一個待討論的議題，以 sub-issue 掛在需求 issue 或 bug issue 下，規則見 §4 | `question`＋`scope:*` |

- 標題寫「要做的事」，不加 Tn 編號；issue 編號即唯一識別。

需求 issue 內文：

```markdown
## 需求

<一句話需求描述>

## 規格變更

- [<功能>.md](<連結>)
  - 新增：<條目>
  - 修改：<原條目> → <新條目>
  - 移除：<條目>

## 本次不包含

- <這次不做、之後可能做的事>（沒有則省略此段）
```

- 「規格變更」列出這次需求對功能規格（`docs/specs/<功能>.md`）的差異；功能規格本身與程式在同一個 commit 更新，格式見 `/req` 的 `spec.md`。

task issue 內文：

```markdown
## 內容

<要做的事>

## 驗收條件

- [ ] <可驗證的完成條件>
- [ ] <專案 `CLAUDE.md`「專案專屬（不同步）」的 `### UI 驗收條件`，一條一行>（涉及 UI 且有此段落時）
- [ ] 畫面配置與操作依原型 [<頁面>.html](docs/prototype/<頁面>.html)（涉及 UI 且專案有 `docs/prototype/` 時）

## 依賴

- #<編號>（沒有則省略此段）
```

討論 issue 標題為「討論：<議題>」，內文：

```markdown
## 問題

<要決定的事，附一個具體例子>

## 選項

- A（推薦）：<做法、結果、推薦理由>
- B：<做法、結果>

## 影響

- <會受影響的 task、步驟或功能規格>

## 結論

未決定
```

## 2. Labels

- 類型：建立 issue 前先讀取 repo 現有的 label，依 label 的說明選一個最符合的類型。
- 範圍：`scope:*`，清單見專案 `CLAUDE.md` 的 `## Issue 設定`；依修改的目錄，可多選。
- `needs-confirmation`：產出需要使用者核對。
- `wontfix`：決定不處理。
- `on-hold`：暫緩處理。不討論、不修改、不執行，也不主動提起；使用者移除 label 或指定編號後才處理。
- 現有 label 都不符合 issue 的性質時，在建立 issue 前主動提議新增 label（名稱、用途、套用到哪些 issue），確認後才建立；不可直接改用最接近的 label。例：要建立一種新性質的 issue，repo 中沒有對應的 label 時，先提議新增，不直接標成 `enhancement`。

## 3. 進度與確認

- issue 開啟＝未完成；以 completed 關閉＝完成。
- 需求進度看需求 issue 的 task issue 完成數，不計入討論 issue（帶 `question` label 的 sub-issue）。
- 勾選框只在使用者確認後才打勾。
- 需要使用者核對的 issue 加上 `needs-confirmation`；使用者核對確認後移除。
- 核對發現問題：重新開啟 issue，在同一個 issue 修正。
- 執行中發現 issue 需要拆分、調整或新增，先提議，確認後才修改。
- 使用者在執行中提出新內容時，動手前先說明屬於哪一類，並等使用者決定：
  - 新功能（例如新增一個按鈕或視窗），或會修改需求 issue 既有條目的需求變更：推薦以 `/req` 處理。
  - 修正目前批次引入的問題，或調整目前 task 的畫面細節（例如欄寬、顏色）：在批次 branch 直接修改；專案有 `docs/prototype/` 時，調整畫面的同一個 commit 也修改對應的原型。
  - 例：#19 進行中提出「明細在獨立視窗開啟」屬於新功能，先說明並推薦 `/req`；提出「左側欄位加寬」屬於畫面細節，在批次 branch 直接修改。

## 4. 討論

- 有待討論的議題時，先把目前找到的議題全部建立成討論 issue，再開始討論。一個議題一個 issue；建立時不另外確認，建立後列出編號與標題。
- 待討論的議題：需要使用者決定，而且會改變功能、畫面、資料或範圍的事。以下不建立討論 issue：技術做法（由 Claude 決定）、流程中固定的確認（例如「確認 issue 清單」「確認 push」）。
- 一次討論一個 issue。使用者決定後，把結論寫進該 issue 的「結論」，更新受影響的 issue 內文，再以 completed 關閉，接著討論下一個。
- 同一個需求或 bug 還有開啟中的討論 issue 時，不開始執行：需求不執行任何 task，bug 不執行下一個步驟。使用者指定可以先做的 task 或步驟除外，只執行指定的項目。
- 執行中發現新的議題時，先建立討論 issue，暫停後續的 task 或步驟，討論完再繼續。
- 例：需求 #105 有「IDENTITY 數值不同時怎麼處理」與「sequence 的執行順序」兩個議題，先建立兩個討論 issue，兩個都關閉後才執行第一個 task；使用者說「#106 可以先做」時，只執行 #106。

## 5. 開發流程

- 需求：一個批次（milestone）對應一個 branch、一個 PR；PR 內文每個 task 一行 `Closes #<編號>`，合併後 issue 自動關閉。
- bug：一個 bug issue 對應一個 branch、一個 PR，PR 內文寫 `Closes #<編號>`。批次 branch 尚未合併時發現由該批引入的問題，直接在批次 branch 修正，不另建 bug issue。
- 需求批次一個 milestone 一個 branch，命名 `claude/milestone-<編號>-<英文主題>`；bug 與單獨的 issue 一個 issue 一個 branch，命名 `claude/issue-<編號>-<英文主題>`。同一個 session 可切換不同 branch，各自開 PR。
- commit subject 結尾加 `(#<編號>)`，整個 subject 仍不超過 72 個字元。
- 需求一律以 milestone 分批，命名 `<需求標題>：<批次目標>`；切分規則見 `/req` 的 `issue-plan.md`。例外：`/req` 簡易流程的需求只開一個 issue，依單獨 issue 處理。
- GitHub 操作一律使用 REST（`gh api`），不使用 `gh api` 以外的 `gh` 子指令與 GraphQL，確保所有環境都能執行。
- 不直接 push 到 `main`、不 force push；push 被拒絕時，先 fetch 再 merge 遠端的 commit，不 rebase。
- 以上兩條限制由 `.claude/hooks/guard-github.mjs` 檢查。
- 沒有使用者明確要求時，不開 PR。
- 開 PR 後，環境有 PR 訂閱工具（`subscribe_pr_activity`）時，立即訂閱該 PR 的動態，不另外詢問；沒有此工具的環境略過。收到事件時仍依本規則處理（push 前確認、不自行合併）；PR 合併或關閉後取消訂閱。
- PR 開啟後再 push commit 時，若 commit 讓 PR 內文與程式不一致，push 的待辦一併列出 PR 內文更新，「確認」時同時執行。
- Project 看板由使用者在 GitHub 網頁管理，Claude 不操作；issue 由 Auto-add 自動加入。
- 掛 sub-issue：`gh api -X POST repos/{owner}/{repo}/issues/<需求編號>/sub_issues -F sub_issue_id=<task 的 id>`（`{owner}/{repo}` 由 `gh` 自動從 git remote 帶入；`id` 不是編號，從 issue 的 `.id` 取得）。

## 6. 交接

使用者輸入「交接」時，在需求 issue 或 bug issue 留言：

```markdown
### 交接備註（YYYY-MM-DD）

- 進行中：<目前在哪個 issue、做到哪裡>
- 待處理：<使用者已指示但尚未完成的事>
- 注意：<接手時需要留意的事>
```

- 只記錄做到一半的上下文，不重複記錄進度。沒有內容的項目省略。
- 已有交接留言時，編輯該留言覆寫，不新增。
- 接續並開始執行下一個動作後，刪除該交接留言。

## 7. 結案

- 完成：所有 sub-issue 關閉後，以 completed 關閉需求 issue。
- 中止：未完成的 sub-issue 與需求 issue 以 not planned 關閉，在需求 issue 留言中止原因。
- 不修正：bug issue 加上 `wontfix`，以 not planned 關閉，留言原因。
- 清理：issue 因 PR 合併而關閉後，不需確認，直接刪除對應的本機 worktree 與本機 branch；遠端 branch 不刪。
