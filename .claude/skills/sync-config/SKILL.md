---
name: sync-config
description: 把 claude-config repo 的 .claude/（skills、hooks、rules、settings）複製到目前的專案並合併，先用表格列出差異，確認後才套用、commit、push 並開 PR。
disable-model-invocation: true
---

# sync-config：`claude-config` → 目前的專案

`zhuang1954dev/claude-config` 的 `.claude/` 是所有專案共用的全域版本。標示 🛑 的地方必須停下，等使用者回覆後才繼續。

## 合併規則

| 內容 | 處理方式 |
|---|---|
| `skills/`、`hooks/`、`rules/` 的同名檔案 | 以 `claude-config` 的版本覆蓋 |
| 只存在於 `claude-config` 的檔案 | 新增到專案 |
| 只存在於專案的檔案 | 保留 |
| `settings.json` | 合併：保留專案的設定，補上 `claude-config` 有而專案沒有的 hook |
| `settings.local.json` | 不處理 |
| 根目錄 `CLAUDE.md` | 不同步。專案專屬內容寫在 `## 專案專屬（不同步）` 段落 |

## 第一步：取得 `claude-config`

- clone 到新的暫存目錄（以下稱 `<clone>`）：

  ```bash
  git clone --depth 1 https://github.com/zhuang1954dev/claude-config <clone>
  ```

- 雲端 session 沒有存取權限時，先用 `add_repo` 加入 `zhuang1954dev/claude-config`（`access: read`）。
- 仍然失敗時，回報錯誤訊息並停下。🛑

## 第二步：列出差異（唯讀）

在專案根目錄執行（把 `<clone>` 換成實際路徑）：

```bash
SRC="<clone>/.claude"
(cd "$SRC" && find skills hooks rules -type f | sort) | while IFS= read -r f; do
  if [ ! -e ".claude/$f" ]; then echo "新增 $f"
  elif ! cmp -s "$SRC/$f" ".claude/$f"; then echo "修改 $f"; diff -u ".claude/$f" "$SRC/$f"
  fi
done
find .claude -type f ! -name settings.local.json | sed 's#^\.claude/##' | sort | while IFS= read -r f; do
  [ -e "$SRC/$f" ] || echo "保留 $f"
done
diff -u .claude/settings.json "$SRC/settings.json"
```

沒有差異時，回報「已是最新，不需要同步」並結束。

有差異時，用一張表格列出，一個檔案一列。🛑 等使用者確認。

| 檔案 | 狀態 | 舊流程（本專案） | 新流程（`claude-config`） |
|---|---|---|---|
| `rules/report-style.md` | 新增 | 無 | 回報格式與範例 |
| `skills/bugfix/SKILL.md` | 修改 | 沒有討論 issue 流程 | 討論完才進行下一個步驟 |
| `skills/deploy/SKILL.md` | 保留 | 本專案的部署流程 | 維持不變 |

- 上表是範例，實際內容依 diff 填寫；「舊流程」「新流程」各用一句話寫出具體差別，不寫「有更新」「內容調整」。
- 狀態：`新增`、`修改`、`合併`（`settings.json`）、`保留`。
- 覆蓋後會消失的專案內容，在表格下方逐條列出，並標示處理方式：
  - 專案專屬（例如專案的 ADR 觸發條件、UI 驗收條件）：移到 `CLAUDE.md` 的 `## 專案專屬（不同步）`。
  - 共用流程的改進，`claude-config` 還沒有：先提議更新 `claude-config`，確認前不覆蓋該檔案。

## 第三步：套用並 commit

1. 切到新的工作 branch（依 `.claude/rules/issue-workflow.md` 的 branch 規則；雲端 session 有指定 branch 時用指定的 branch）。
2. 把上一步確認的專案專屬內容寫入 `CLAUDE.md`。
3. 在專案根目錄執行，略過使用者決定不覆蓋的檔案：

   ```bash
   SRC="<clone>/.claude"
   mkdir -p .claude
   for d in skills hooks rules; do cp -R "$SRC/$d" .claude/; done
   node - "$SRC/settings.json" .claude/settings.json <<'JS'
   const fs = require('node:fs');
   const [src, dst] = process.argv.slice(2);
   const from = JSON.parse(fs.readFileSync(src, 'utf8'));
   const to = fs.existsSync(dst) ? JSON.parse(fs.readFileSync(dst, 'utf8')) : {};
   const before = JSON.stringify(to);
   for (const [event, groups] of Object.entries(from.hooks ?? {})) {
     to.hooks ??= {};
     to.hooks[event] ??= [];
     for (const group of groups) {
       const same = to.hooks[event].filter((g) => g.matcher === group.matcher);
       const known = new Set(same.flatMap((g) => g.hooks.map((h) => h.command)));
       const missing = group.hooks.filter((h) => !known.has(h.command));
       if (missing.length === 0) continue;
       if (same.length > 0) same[0].hooks.push(...missing);
       else to.hooks[event].push({ ...group, hooks: missing });
     }
   }
   if (JSON.stringify(to) !== before) fs.writeFileSync(dst, JSON.stringify(to, null, 2) + '\n');
   JS
   ```

4. 重新執行第二步的比對，確認只剩下「保留」與略過的檔案。
5. commit，subject 用 `chore: 同步 claude-config 的 .claude`。🛑 等使用者確認 push 並開 PR。

## 第四步：push 並開 PR

- push 到工作 branch，不直接 push 到 `main`、不 force push。
- 用 REST 開 PR（`gh api repos/{owner}/{repo}/pulls`），內文附上第二步的差異表。
- 回報 PR 連結，由使用者合併。
