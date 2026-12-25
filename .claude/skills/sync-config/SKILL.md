---
name: sync-config
description: 把本 repo 的 .claude/（skills、hooks、rules）同步到 claude-config repo 的 dev-workflow plugin，列出差異，確認後 commit、push 並開 PR。
disable-model-invocation: true
---

# sync-config：`.claude/` → `claude-config`

單向同步：本 repo 的 `.claude/` → `zhuang1954dev/claude-config` 的 `plugins/dev-workflow/`。標示 🛑 的地方必須停下，等使用者回覆後才繼續。執行期間不修改本 repo 的檔案。

## 同步規則

| 本 repo 的 `.claude/` | `plugins/dev-workflow/` | 處理方式 |
|---|---|---|
| `skills/` | `skills/` | 複製，`.claude/skills/` 改成 `${CLAUDE_PLUGIN_ROOT}/skills/` |
| `skills/req/templates/adr.md` | 同名檔案 | 不覆蓋，只列出差異（觸發條件是各專案專屬內容） |
| `skills/sync-config/` | 無 | 不同步 |
| `hooks/*.mjs` | `hooks/` | 複製 |
| `settings.json` | `hooks/hooks.json` | 不複製；hook 的事件、matcher 或執行的檔案不同時，列出差異 |
| `rules/` | `rules/` | 複製。plugin 不會自動載入 rules，其他專案要自行複製到 `.claude/rules/` |
| `settings.local.json` | 無 | 不同步 |

只存在於 `claude-config` 的檔案一律保留，只列出清單（`hooks/hooks.json` 除外，它是 plugin 必要的設定，不列出）。

## 第一步：取得 `claude-config`

- clone 到新的暫存目錄（以下稱 `<clone>`），不使用既有的 clone，確保內容是遠端最新的 `main`：

  ```bash
  git clone https://github.com/zhuang1954dev/claude-config <clone>
  ```

- 雲端 session 沒有存取權限時，先用 `add_repo` 加入 `zhuang1954dev/claude-config`（`access: push`）。
- 仍然失敗時，回報錯誤訊息並停下。🛑

## 第二步：套用到暫存目錄並列出差異

在本 repo 根目錄執行（把 `<clone>` 換成實際路徑）。這一步只修改暫存目錄，不 commit：

```bash
set -euo pipefail
SRC="$PWD/.claude"
CLONE="<clone>"
DST="$CLONE/plugins/dev-workflow"

git -C "$CLONE" switch -c "claude/sync-config-$(date +%Y%m%d%H%M%S)"
cd "$SRC"
find skills hooks rules -type f | sort | while IFS= read -r f; do
  case "$f" in
    skills/req/templates/adr.md|skills/sync-config/*) continue ;;
  esac
  mkdir -p "$(dirname "$DST/$f")"
  case "$f" in
    skills/*) sed 's#\.claude/skills/#${CLAUDE_PLUGIN_ROOT}/skills/#g' "$f" > "$DST/$f" ;;
    *) cp "$f" "$DST/$f" ;;
  esac
done

git -C "$CLONE" add -A
echo "== 新增、修改的檔案"
git -C "$CLONE" diff --cached --stat --summary
echo "== 只存在於 claude-config 的檔案"
(cd "$DST" && find skills hooks rules -type f | sort) | while IFS= read -r f; do
  [ "$f" = hooks/hooks.json ] || [ -e "$SRC/$f" ] || echo "$f"
done
echo "== adr.md 差異（不同步）"
diff -u "$DST/skills/req/templates/adr.md" skills/req/templates/adr.md || true
```

接著檢查：

1. 比對 `settings.json` 與 `hooks/hooks.json` 的 hook 設定。
2. 在同步的檔案中搜尋本專案專屬的內容（專案名稱、目錄、技術名稱），找到時列出 `檔案:行號`。
3. 執行 `claude plugin validate <clone>/plugins/dev-workflow`；沒有 `claude` 指令時註明「未驗證」。

沒有新增或修改的檔案時，回報「已是最新，不需要同步」並結束。

有差異時，用一張表格列出全部差異，一個檔案一列，表格下方再列檢查結果。🛑 等使用者確認。

| 檔案 | 狀態 | 舊流程（遠端 `claude-config`） | 新流程（本 repo） |
|---|---|---|---|
| `rules/report-style.md` | 新增 | 無 | 回報格式與範例 |
| `skills/bugfix/SKILL.md` | 修改 | 沒有討論 issue 流程 | 討論完才進行下一個步驟 |
| `skills/req/templates/adr.md` | 不同步 | `package.json` 等觸發條件 | 維持不變 |
| `plugin.json` | 版本 | 0.2.0 | 0.3.0 |

- 上表是範例，實際內容依 diff 填寫；「舊流程」「新流程」各用一句話寫出具體差別，不寫「有更新」「內容調整」。
- 狀態：`新增`、`修改`、`不同步`（`adr.md` 或 hook 設定有差異時）、`保留`（只存在於 `claude-config` 的檔案）、`版本`。

## 第三步：更新版本並 commit

- `plugins/dev-workflow/.claude-plugin/plugin.json` 的 `version`：minor 加 1，patch 歸 0（例如 0.2.0 → 0.3.0）。
- 在 `<clone>` commit，subject 用 `feat: sync dev-workflow from DbSchemaMeangement`。
- 列出 commit 與 branch 名稱。🛑 等使用者確認 push 並開 PR。

## 第四步：push 並開 PR

- `git -C <clone> push -u origin <branch>`，不直接 push 到 `main`、不 force push。
- 用 REST 開 PR：`gh api repos/zhuang1954dev/claude-config/pulls -f title=<標題> -f head=<branch> -f base=main -f body=<內文>`。內文列出新增、修改的檔案，以及版本變更。
- 回報 PR 連結，由使用者合併。合併前不刪除 `<clone>`。
