---
name: req
description: 需求管理流程：將需求分類寫入規範（CLAUDE.md / rules）、ADR 與功能規格變更、拆解成 GitHub Issues（需求 issue＋task sub-issue）並逐項執行，完成後關閉需求 issue。不帶參數時接續開啟中的需求 issue。
argument-hint: [需求描述]（不帶參數＝接續進度）
disable-model-invocation: true
---

# req：需求 → 規範 → 規格變更 → Issues → 逐項執行

收到需求時**不要直接動手實作**。依下列步驟進行；標示 🛑 的地方必須停下，等使用者回覆後才繼續。

使用者輸入：$ARGUMENTS

範本檔位於 `${CLAUDE_SKILL_DIR}/templates/`，執行到對應步驟時才讀取：

| 範本 | 用途 |
|---|---|
| `spec.md` | 功能規格格式與規則（第五、七步） |
| `adr.md` | ADR 格式、觸發條件與取代規則（第四、七步） |
| `issue-plan.md` | issue 拆解規則與確認清單格式（第六步） |
| `progress-summary.md` | 接續時的進度摘要（第一步） |
| `module-settings.md` | req 設定的詢問與模組規範搬移檢查（第四步） |
| `readme.md` | README.md 結構（第六、七步） |

**核心原則**：issue 的開關狀態與 `needs-confirmation` label 是進度的唯一依據，換對話後依此接續。issue 格式、label、開發流程、交接與結案規則一律依 `.claude/rules/issue-workflow.md`。

## 第一步：判斷狀態

查詢開啟中的需求 issue（開啟中、且 `sub_issues_summary.total` 大於 0 的 issue），依下表處理：

| 情況 | 行為 |
|---|---|
| 無參數，有開啟中的需求 issue | 讀取 `progress-summary.md`，顯示進度摘要。🛑 等使用者輸入「繼續」或「確認」後進入第七步 |
| 無參數，無開啟中的需求 issue | 詢問「請描述這次的需求」。🛑 取得後進入第二步 |
| 有參數，有開啟中的需求 issue | 提醒有進行中的需求並列出標題，詢問要「先完成舊的」或「追加新需求」。🛑 依回覆進入第七步或第二步 |
| 有參數，無開啟中的需求 issue | 進入第二步 |

## 第二步：解析需求

- 需求有不清楚之處，先提問釐清，**一次只問一題**。🛑
- 需求已足夠明確時，用一兩句話複述你理解的需求，進入下一步。

## 第三步：掃描專案（唯讀）

- 查看專案根目錄結構，判斷語言/框架、模組劃分與現況。
- 讀取既有的根目錄 `CLAUDE.md`（含 `## req 設定`）、相關模組目錄的 `CLAUDE.md`、`.claude/rules/`、開啟中的 issues、`docs/specs/`（功能規格）、`docs/adr/`、`README.md`（若存在）。
- 此步驟不做任何修改。

## 簡易流程判定

掃描後判斷需求是否同時符合以下三點：

1. 只拆得出 1 個 task。
2. 沒有命中 `adr.md` 的觸發條件。
3. 最多影響 1 份功能規格。

- 符合：提出「建議走簡易流程」並各用一句話說明三點的判定理由。🛑 使用者確認後改走下方「簡易流程」，不進入第四步。
- 不符合，或使用者不同意：照常進入第四步（完整流程）。

### 簡易流程

1. 顯示確認清單。🛑 確認後才寫入規範、建立 issue：

   ```
   簡易流程：<需求標題>
   規範增補：<存放位置>：<內容>（沒有則省略）
   規格變更：<功能>.md 新增／修改／移除的條目（沒有則省略）
   issue：<標題>｜<類型>｜<scope>｜需確認（不需確認則省略）

   輸入「確認」建立 issue，或告知需要調整的地方。
   ```

   - 規範增補的分類與存放位置同第四步；規格變更的格式同第五步。
2. 建立一個 issue：內文用 task issue 格式，在「內容」之後加上「規格變更」段落（格式同需求 issue）；不建 milestone、不掛 sub-issue。回報「issue #<編號> 已建立，輸入『開始』執行」。🛑
3. 使用者說「開始」後：branch 依 `issue-workflow.md` §4 單獨 issue 的命名；執行、驗證、commit 同第七步每個 task 的流程 1～4。
4. 開 PR：內文寫 `Closes #<編號>`，回報改了什麼、驗證結果、需要核對的重點。🛑 等使用者合併並在部署環境核對。
5. 使用者確認後移除 `needs-confirmation`，在驗收條件打勾。

- 簡易流程的 issue 沒有 sub-issue，第一步不會偵測為進行中的需求；中斷後由使用者以 issue 編號指示接續。

## 第四步：分類並處理規範

**先檢查 req 設定**（根目錄 CLAUDE.md 存在時）：

- 沒有 `## req 設定` → 讀取 `module-settings.md`，依「一、沒有設定時」詢問。🛑
- 模組規範為「啟用」→ 讀取 `module-settings.md`，依「二、設定為啟用時」做搬移檢查。

接著把這次需求帶來的內容逐條分類：

| 分類 | 判斷 | 存放位置 |
|---|---|---|
| 長期規範 | 開發時要遵守的規則（怎麼寫程式） | 依下表 |
| 功能規格 | 產品目前的行為（做什麼） | 第五步列入規格變更，第七步寫入 `docs/specs/<功能>.md` |
| 架構決策 | 命中 `adr.md` 的觸發條件 | 第四步詢問後寫入 `docs/adr/` |
| 本次範圍 | 只對這次需求有效（例如本次不做、之後可能做） | 只寫在需求 issue |

長期規範的存放位置：

| 規範類型 | 存放位置 |
|---|---|
| 跨模組的長期規範（技術選型、目錄結構、共用慣例） | 根目錄 `CLAUDE.md` |
| 單一模組的長期規範 | 模組規範「啟用」：`<模組目錄>/CLAUDE.md`（該模組有專屬規範時才建立）<br>模組規範「停用」：根目錄 `CLAUDE.md` |
| 依檔案類型、橫跨多模組的規範（例如所有 migration、所有 controller） | `.claude/rules/<主題>.md`，frontmatter 加 `paths:` glob |

`.claude/rules/` 檔案格式：

```markdown
---
paths:
  - "db/migrations/**"
---

# <主題>

- <規範>
```

**架構決策（ADR）**

- 讀取 `adr.md`，逐條比對觸發條件。命中任一條時，列出命中的條件並詢問「要不要寫 ADR」。🛑 不可自行判斷略過。
- 使用者要寫時，依範本產出 ADR；「背景」「選項」「決定」只寫使用者說過或有來源（`#編號`）的內容，沒有來源寫「未記錄」。🛑 確認後寫入 `docs/adr/`。
- 推翻既有決策時，新增 ADR，並把舊 ADR 的「狀態」改為「已被 <編號> 取代」；舊 ADR 其他內容不動。

**情況 A：根目錄 CLAUDE.md 不存在**

依需求與專案現況產出大綱（不是完整內容）：

```
## 專案 CLAUDE.md 大綱

- 專案名稱：xxx
- 語言/框架：xxx
- 專案目標：xxx
- 特殊規範：
  - xxx
- 任務管理：GitHub Issues，規則見 .claude/rules/issue-workflow.md
- req 設定：模組規範 <啟用/停用>（理由：xxx，判斷方式見 module-settings.md）

另需建立：
- <模組目錄>/CLAUDE.md：xxx（沒有則省略）
- .claude/rules/<主題>.md：xxx（沒有則省略）

確認大綱後輸入「確認」，或告知需要調整的地方。
```

🛑 等使用者確認後才建立檔案。

**情況 B：根目錄 CLAUDE.md 已存在**

- 有新的長期規範時，依存放位置分組列出「建議增補內容」。🛑 確認後才寫入。
- 沒有需要增補的內容，直接告知「規範無需更新」並進入下一步。

**規則**

- 只寫專案特有的內容，不重複全域 CLAUDE.md 已有的設定。
- 根目錄 CLAUDE.md 控制在 200 行以內；超過時提議把只與部分程式碼相關的內容移到模組 CLAUDE.md 或 `.claude/rules/`。
- 確保根目錄 CLAUDE.md 內有一行引用：`任務以 GitHub Issues 管理，規則見 [.claude/rules/issue-workflow.md](.claude/rules/issue-workflow.md)`；沒有就一併補上。
- 確保 `.claude/rules/issue-workflow.md` 存在；不存在時提議建立。🛑
- 功能規格與本次範圍不寫入 CLAUDE.md。
- 模組規範「停用」時不建立新的模組 CLAUDE.md；已存在的保留不動。
- 使用繁體中文，技術專有名詞保留英文。

## 第五步：規劃規格變更

- 讀取 `spec.md`，找出受影響的功能規格；沒有對應的功能時，新增一份功能規格。
- 第四步分類為「功能規格」的內容，依功能規格列出新增／修改／移除的條目（格式見 `.claude/rules/issue-workflow.md` 的需求 issue 內文）；「本次範圍」列入「本次不包含」。
- 🛑 等使用者確認後進入第六步。此步不修改規格檔，確認的內容在第六步寫入需求 issue 內文。

## 第六步：建立 Issues

- 讀取 `issue-plan.md`，依拆解規則將需求拆解成 task。
- 根目錄沒有 `README.md` 時，加一個 task：`依 readme.md 建立 README.md`（`documentation`，需確認）。
- 先**顯示 issue 清單給使用者確認**。🛑 確認後才建立。
- 建立順序：需求 issue → 每個批次一個 milestone → 各 task issue（歸入所屬 milestone）→ 掛成需求 issue 的 sub-issue。
- 依賴以 `#<編號>` 寫入 task issue 的「依賴」段落（建立後才知道編號，依序建立並回填）。

建立後回報：

```
需求 issue #<編號> 已建立，共 N 個 task。
輸入「開始」執行 #<第一個 task 編號>。
```

🛑 停下，不要自行開始執行。

## 第七步：逐項執行

一個批次一個 branch、一個 PR（見 `issue-workflow.md` §4）。依 milestone 順序執行，前一批的 PR 合併後才開始下一批。

使用者說「開始」或「繼續」後，**自動依序完成目前批次的所有 task，task 之間不停下、不回報**：每次取第一個開啟中、尚未 commit（批次 branch 上沒有 subject 含 `(#<編號>)` 的 commit）、且「依賴」的 issue 都已完成（已關閉，或為同批次中已 commit 的 task）的 task。

每個 task 的流程：

1. 執行。若 task 改變使用者看得到的功能、操作方式或限制：
   - 依需求 issue 的「規格變更」更新對應的功能規格（格式見 `spec.md`）。
   - 讀取 `readme.md`，更新 `README.md` 對應段落。
   - 兩者與程式放在同一個 commit。
2. 驗證：測試通過、建置成功，涉及 UI 時盡量實際操作確認。
3. commit（subject 結尾加 `(#<編號>)`）並 push 到批次 branch。
4. 需確認 task：在 issue 加上 `needs-confirmation`。

只有以下情況中途停下，說明狀況並提出建議。🛑

- 需求有多種合理解讀，且選錯會造成明顯返工。
- 需要規格以外的決定（例如新增依賴套件、變更資料格式）；命中 `adr.md` 觸發條件時，一併詢問要不要寫 ADR。
- 同一個錯誤修正 2 次仍失敗。
- 發現 task 需要拆分、調整或新增（見「其他規則」）。

批次的 task 全部 commit 後：

1. 開 PR 前檢查：
   - 需求 issue「規格變更」中屬於本批的每一條，都已反映在功能規格；執行中調整過規格時，需求 issue 內文同步修改。
   - 比對批次 diff 與 `adr.md` 的觸發條件；命中卻沒有新增 ADR 時，在回報中獨立列出「ADR 觸發未記錄」。
2. 開批次 PR：內文每個 task 一行 `Closes #<編號>`，並列出需要核對的 task 與重點。回報各 task 改了什麼、驗證結果、README 改了哪裡、合併部署後需要核對的重點。🛑 等使用者合併並在部署環境核對。
3. 依核對結果處理：
   - 合併前要求修改 → 在批次 branch 修改並 push。🛑 繼續等待。
   - 合併後核對發現問題 → 重新開啟該 issue，併入下一批修正。
   - 使用者確認 → 移除該批所有 `needs-confirmation`，在各 issue 驗收條件打勾，關閉 milestone。
4. 回報「<批次名稱> 已完成」，提示「輸入『繼續』執行下一批」。🛑 停下等待。

其他規則：

- 執行中發現 task 需要拆分、調整或新增，先提議變更內容。🛑 確認後才修改 issue。
- 若需求 issue 有交接留言，開始執行第一個動作後刪除該留言。
- 該需求所有 sub-issue 都關閉且沒有 `needs-confirmation` 後，依 `issue-workflow.md` §6 以 completed 關閉需求 issue（有交接留言時一併刪除），回報「<需求標題> 已全部完成」。
- 使用者決定中止需求時，依 `issue-workflow.md` §6「中止」處理，並移除所有 `needs-confirmation`。

## 交接指令

流程進行中，使用者輸入「交接」時：

- 依 `issue-workflow.md` §5 在需求 issue 留言（或編輯既有的交接留言）。
- 寫入後回報：「交接備註已寫入 #<編號>。下次輸入 `/req` 即可接續。」
